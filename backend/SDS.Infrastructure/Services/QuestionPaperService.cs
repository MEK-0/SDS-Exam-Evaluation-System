// Sınavın sürümlü soru kâğıtlarını saklar, ayrıştırma önizlemesi üretir ve kullanıcının onayladığı soruları kaydeder.
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class QuestionPaperService(SdsDbContext dbContext, IAccessPolicy accessPolicy, ICurrentUser currentUser, IQuestionPaperParser parser, IAuditLog auditLog, IBookletMappingSuggestionGenerator? suggestionGenerator = null) : IQuestionPaperService
{
    private const int MaximumQuestionCount = 200;
    private const int MaximumFileNameLength = 200;
    private const string OptionLetters = "ABCDE";
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);

    public async Task<QuestionPaperPreviewResponse?> UploadAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken, string? bookletCode = null)
    {
        var exam = await GetExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınav için sınav kağıdı yüklenemez.");
        var codes = await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken);
        var paperCode = ValidateBookletCode(bookletCode, codes);
        var bytes = await ReadLimitedAsync(content, cancellationToken);
        var safeName = SafeFileName(fileName);
        var format = QuestionPaperFileInspector.Inspect(bytes, safeName);
        var result = await parser.ParseAsync(bytes, format, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var versionNo = (await dbContext.QuestionPaperVersions.Where(item => item.ExamId == examId).MaxAsync(item => (int?)item.VersionNo, cancellationToken) ?? 0) + 1;
        var paper = new QuestionPaperVersion
        {
            Id = Guid.NewGuid(),
            ExamId = examId,
            VersionNo = versionNo,
            BookletCode = paperCode,
            FileName = safeName,
            Format = format,
            SizeBytes = bytes.Length,
            Content = bytes,
            IsParseable = result.Parsed,
            ParseError = result.Error,
            UploadedAt = DateTime.UtcNow,
            UploadedByUserId = currentUser.Get().Id
        };
        dbContext.QuestionPaperVersions.Add(paper);
        await auditLog.WriteAsync(AuditActions.QuestionPaperUploaded, "Exam", examId, null, $"VersionNo={versionNo};File={safeName};Booklet={QuestionPaperBooklets.Resolve(paperCode, codes) ?? "-"}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var names = await LoadUserNamesAsync([paper.UploadedByUserId], cancellationToken);
        return new QuestionPaperPreviewResponse(ToResponse(ToSummary(paper), names, codes), result);
    }

    public async Task<QuestionPaperListResponse?> ListAsync(Guid examId, CancellationToken cancellationToken)
    {
        if (await GetExamAsync(examId, false, cancellationToken) is null) return null;
        var codes = await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken);
        var papers = await Summaries(dbContext.QuestionPaperVersions.AsNoTracking().Where(item => item.ExamId == examId))
            .ToListAsync(cancellationToken);
        var approvals = await QuestionPaperBooklets.LoadLatestApprovalsAsync(dbContext, examId, codes, cancellationToken);
        var userIds = papers.Select(item => item.UploadedByUserId).Concat(approvals.Values.Select(item => item.ApprovedByUserId)).ToList();
        var names = await LoadUserNamesAsync(userIds, cancellationToken);
        var referenceCode = QuestionPaperBooklets.ReferenceCode(codes);
        var referenceApproval = approvals.GetValueOrDefault(referenceCode ?? string.Empty);
        var statuses = codes
            .OrderBy(code => code == referenceCode ? 0 : 1)
            .ThenBy(code => code)
            .Select(code => new BookletPaperStatus(
                code,
                code == referenceCode,
                papers.Count(item => QuestionPaperBooklets.Resolve(item.BookletCode, codes) == code),
                approvals.TryGetValue(code, out var approval) ? ToApprovalResponse(ToSummary(approval), names) : null))
            .ToList();
        return new QuestionPaperListResponse(
            papers.OrderByDescending(item => item.VersionNo).Select(item => ToResponse(item, names, codes)).ToList(),
            referenceApproval is null ? null : ToApprovalResponse(ToSummary(referenceApproval), names),
            statuses);
    }

    public async Task<QuestionPaperFile?> DownloadAsync(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        if (await GetExamAsync(examId, false, cancellationToken) is null) return null;
        var paper = await dbContext.QuestionPaperVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == paperId && item.ExamId == examId, cancellationToken);
        if (paper is null) return null;
        var contentType = paper.Format == QuestionPaperFormat.Pdf
            ? "application/pdf"
            : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        return new QuestionPaperFile(paper.Content, contentType, paper.FileName);
    }

    public async Task<QuestionPaperPreviewResponse?> PreviewAsync(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        if (await GetExamAsync(examId, false, cancellationToken) is null) return null;
        var paper = await dbContext.QuestionPaperVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == paperId && item.ExamId == examId, cancellationToken);
        if (paper is null) return null;
        var result = await parser.ParseAsync(paper.Content, paper.Format, cancellationToken);
        var names = await LoadUserNamesAsync([paper.UploadedByUserId], cancellationToken);
        var codes = await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken);
        return new QuestionPaperPreviewResponse(ToResponse(ToSummary(paper), names, codes), result);
    }

    public async Task<bool> DeleteAsync(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, true, cancellationToken);
        if (exam is null) return false;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın sınav kağıdı silinemez.");
        var paper = await dbContext.QuestionPaperVersions.AsNoTracking()
            .Where(item => item.Id == paperId && item.ExamId == examId)
            .Select(item => new { item.Id, item.VersionNo, item.FileName, item.BookletCode })
            .SingleOrDefaultAsync(cancellationToken);
        if (paper is null) return false;
        var codes = await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken);
        var bookletCode = QuestionPaperBooklets.Resolve(paper.BookletCode, codes);
        var wasApproved = await dbContext.QuestionPaperApprovals.AnyAsync(item => item.QuestionPaperVersionId == paperId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.QuestionPaperApprovals.Where(item => item.QuestionPaperVersionId == paperId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.QuestionPaperAiParses.Where(item => item.QuestionPaperVersionId == paperId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.QuestionPaperVersions.Where(item => item.Id == paperId).ExecuteDeleteAsync(cancellationToken);
        if (wasApproved) await DeletePendingSuggestionsAsync(examId, bookletCode, codes, cancellationToken);
        await auditLog.WriteAsync(AuditActions.QuestionPaperDeleted, "Exam", examId, $"VersionNo={paper.VersionNo};File={paper.FileName};Booklet={bookletCode ?? "-"}", null, null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task DeletePendingSuggestionsAsync(Guid examId, string? bookletCode, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var isReference = bookletCode is null || bookletCode == QuestionPaperBooklets.ReferenceCode(codes);
        var query = dbContext.BookletMappingSuggestions.Where(item => item.ExamId == examId);
        if (!isReference) query = query.Where(item => item.Booklet.BookletCode == bookletCode);
        await query.ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<QuestionPaperApprovalResponse?> ApproveAsync(Guid examId, Guid paperId, ApproveQuestionPaperRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın sınav kağıdı onaylanamaz.");
        var paper = await Summaries(dbContext.QuestionPaperVersions.AsNoTracking().Where(item => item.Id == paperId && item.ExamId == examId))
            .SingleOrDefaultAsync(cancellationToken);
        if (paper is null) return null;
        var aiParse = await dbContext.QuestionPaperAiParses.AsNoTracking().SingleOrDefaultAsync(item => item.QuestionPaperVersionId == paperId, cancellationToken);
        if (!paper.IsParseable && aiParse is null) throw new InvalidOperationException("Ayrıştırılamayan sınav kağıdı onaylanamaz.");
        var questions = ValidateQuestions(request);
        var codes = await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken);
        var bookletCode = QuestionPaperBooklets.Resolve(paper.BookletCode, codes);
        var (source, model) = await ResolveSourceAsync(paperId, paper.IsParseable, aiParse, questions, cancellationToken);
        var approval = new QuestionPaperApproval
        {
            Id = Guid.NewGuid(),
            QuestionPaperVersionId = paperId,
            QuestionsJson = JsonSerializer.Serialize(questions, ContentOptions),
            ApprovedAt = DateTime.UtcNow,
            ApprovedByUserId = currentUser.Get().Id,
            Source = source,
            AiModel = model
        };
        dbContext.QuestionPaperApprovals.Add(approval);
        await auditLog.WriteAsync(AuditActions.QuestionPaperApproved, "Exam", examId, null, $"VersionNo={paper.VersionNo};Questions={questions.Count};Source={source};Booklet={bookletCode ?? "-"}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        var names = await LoadUserNamesAsync([approval.ApprovedByUserId], cancellationToken);
        var summary = await GenerateSuggestionsAsync(examId, bookletCode, codes, cancellationToken);
        var response = ToApprovalResponse(new ApprovalSummary(approval.Id, paperId, paper.VersionNo, approval.ApprovedAt, approval.ApprovedByUserId, approval.QuestionsJson, source, model, bookletCode), names);
        return response with { Suggestion = summary };
    }

    private async Task<BookletSuggestionSummary?> GenerateSuggestionsAsync(Guid examId, string? bookletCode, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (suggestionGenerator is null || bookletCode is null || codes.Count < 2) return null;
        var isReference = bookletCode == QuestionPaperBooklets.ReferenceCode(codes);
        try
        {
            var summaries = await suggestionGenerator.GenerateAsync(examId, isReference ? null : bookletCode, cancellationToken);
            return summaries.FirstOrDefault() ?? await BuildDeferredSummaryAsync(examId, bookletCode, codes, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<BookletSuggestionSummary?> BuildDeferredSummaryAsync(Guid examId, string bookletCode, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var keyCodes = await QuestionPaperBooklets.LoadKeyCodesAsync(dbContext, examId, cancellationToken);
        if (codes.All(keyCodes.Contains)) return null;
        var approvals = await QuestionPaperBooklets.LoadLatestApprovalsAsync(dbContext, examId, codes, cancellationToken);
        if (codes.Any(code => !approvals.ContainsKey(code))) return null;
        return new BookletSuggestionSummary(bookletCode, 0, 0, 0, 0, "Kitapçıkların kâğıtları onaylandı. Cevap anahtarı kaydedilince eşleme önerileri hazırlanacak; Eşleştirme adımında kontrol edip onaylayın.");
    }

    private static string? ValidateBookletCode(string? bookletCode, IReadOnlyCollection<string> codes)
    {
        var code = Clean(bookletCode)?.ToUpperInvariant();
        if (code is null) return null;
        if (codes.Count == 0) throw new ArgumentException("Kitapçık seçilemedi: önce cevap anahtarında kitapçıkları tanımlayın.");
        if (!codes.Contains(code)) throw new ArgumentException($"{code} kitapçığı bu sınavda tanımlı değil.");
        return code;
    }

    private async Task<(QuestionPaperParseSource Source, string? Model)> ResolveSourceAsync(
        Guid paperId,
        bool isParseable,
        QuestionPaperAiParse? aiParse,
        IReadOnlyList<ApprovedQuestion> approved,
        CancellationToken cancellationToken)
    {
        if (isParseable)
        {
            var paper = await dbContext.QuestionPaperVersions.AsNoTracking().Where(item => item.Id == paperId).Select(item => new { item.Content, item.Format }).SingleAsync(cancellationToken);
            var rule = await parser.ParseAsync(paper.Content, paper.Format, cancellationToken);
            if (rule.Parsed && AreSame(approved, ToApproved(rule.Questions))) return (QuestionPaperParseSource.Rule, null);
        }

        if (aiParse is null) return (QuestionPaperParseSource.ManuallyEdited, null);
        var stored = JsonSerializer.Deserialize<QuestionPaperParseResult>(aiParse.ResultJson, ContentOptions);
        var same = stored is not null && AreSame(approved, ToApproved(stored.Questions));
        return (same ? QuestionPaperParseSource.Ai : QuestionPaperParseSource.ManuallyEdited, aiParse.Model);
    }

    private static List<ApprovedQuestion> ToApproved(IEnumerable<ParsedPaperQuestion> questions)
    {
        return questions
            .OrderBy(item => item.Number)
            .Select(item => new ApprovedQuestion(
                item.Number,
                Clean(item.Text),
                item.Options.Select(option => new ParsedPaperOption(option.Label.Trim().ToUpperInvariant(), Clean(option.Text))).ToList(),
                Clean(item.Answer)?.ToUpperInvariant(),
                item.Points))
            .ToList();
    }

    private static bool AreSame(IReadOnlyList<ApprovedQuestion> left, IReadOnlyList<ApprovedQuestion> right)
    {
        if (left.Count != right.Count) return false;
        for (var index = 0; index < left.Count; index++)
        {
            var first = left[index];
            var second = right[index];
            if (first.Number != second.Number || first.Text != second.Text || first.Answer != second.Answer || first.Points != second.Points) return false;
            var firstOptions = first.Options.OrderBy(item => item.Label).ToList();
            var secondOptions = second.Options.OrderBy(item => item.Label).ToList();
            if (!firstOptions.SequenceEqual(secondOptions)) return false;
        }

        return true;
    }

    private async Task<Exam?> GetExamAsync(Guid examId, bool forEdit, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        var allowed = forEdit
            ? await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)
            : await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken);
        return allowed ? exam : null;
    }

    private static List<ApprovedQuestion> ValidateQuestions(ApproveQuestionPaperRequest request)
    {
        if (request.Questions is null || request.Questions.Count == 0) throw new ArgumentException("Onaylanacak en az bir soru gereklidir.");
        if (request.Questions.Count > MaximumQuestionCount) throw new ArgumentException($"En fazla {MaximumQuestionCount} soru onaylanabilir.");
        if (request.Questions.Select(item => item.Number).Distinct().Count() != request.Questions.Count) throw new ArgumentException("Soru numaraları yinelenemez.");
        var questions = new List<ApprovedQuestion>();
        foreach (var question in request.Questions.OrderBy(item => item.Number))
        {
            if (question.Number is < 1 or > MaximumQuestionCount) throw new ArgumentException($"Soru numarası 1 ile {MaximumQuestionCount} arasında olmalıdır.");
            if (question.Text?.Length > 5000) throw new ArgumentException($"{question.Number}. sorunun metni en fazla 5000 karakter olabilir.");
            if (question.Points is < 0 or > 1000) throw new ArgumentException($"{question.Number}. sorunun puanı 0 ile 1000 arasında olmalıdır.");
            var options = (question.Options ?? []).Select(item => new ParsedPaperOption((item.Label ?? string.Empty).Trim().ToUpperInvariant(), Clean(item.Text))).ToList();
            if (options.Any(item => item.Label.Length != 1 || !OptionLetters.Contains(item.Label[0])) || options.Select(item => item.Label).Distinct().Count() != options.Count)
            {
                throw new ArgumentException($"{question.Number}. sorunun şık harfleri A-E arasında ve yinelenmeden girilmelidir.");
            }

            if (options.Any(item => item.Text?.Length > 2000)) throw new ArgumentException($"{question.Number}. sorunun şık metni en fazla 2000 karakter olabilir.");
            var answer = Clean(question.Answer)?.ToUpperInvariant();
            if (answer is not null && (answer.Length != 1 || !OptionLetters.Contains(answer[0]))) throw new ArgumentException($"{question.Number}. sorunun cevabı A-E arasında olmalı ya da boş bırakılmalıdır.");
            questions.Add(new ApprovedQuestion(question.Number, Clean(question.Text), options, answer, question.Points));
        }

        return questions;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<byte[]> ReadLimitedAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > QuestionPaperFileInspector.MaximumFileSize) throw new ArgumentException("Sınav kağıdı boyutu 10 MB sınırını aşamaz.");
        }

        return buffer.ToArray();
    }

    private static string SafeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        name = new string(name.Where(character => !char.IsControl(character) && !"\"<>:|?*;".Contains(character) && char.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.Format).ToArray()).Trim();
        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name).Trim('.', ' ');
        if (stem.Length == 0) stem = "soru-dosyasi";
        if (stem.Length + extension.Length > MaximumFileNameLength) stem = stem[..Math.Max(1, MaximumFileNameLength - extension.Length)];
        return stem + extension;
    }

    private static IQueryable<PaperSummary> Summaries(IQueryable<QuestionPaperVersion> query) => query.Select(item => new PaperSummary(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, item.UploadedByUserId, item.BookletCode));

    private static PaperSummary ToSummary(QuestionPaperVersion item) => new(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, item.UploadedByUserId, item.BookletCode);

    private static ApprovalSummary ToSummary(BookletApproval item) => new(item.ApprovalId, item.PaperId, item.VersionNo, item.ApprovedAt, item.ApprovedByUserId, item.QuestionsJson, item.Source, item.AiModel, item.BookletCode);

    private async Task<Dictionary<Guid, string>> LoadUserNamesAsync(IReadOnlyCollection<Guid?> ids, CancellationToken cancellationToken)
    {
        var userIds = ids.Where(item => item.HasValue).Select(item => item!.Value).Distinct().ToList();
        return await dbContext.Users.AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.DisplayName, cancellationToken);
    }

    private static string NameOf(Guid? userId, IReadOnlyDictionary<Guid, string> names) => userId.HasValue && names.TryGetValue(userId.Value, out var name) ? name : string.Empty;

    private static QuestionPaperResponse ToResponse(PaperSummary item, IReadOnlyDictionary<Guid, string> names, IReadOnlyCollection<string> codes) => new(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, NameOf(item.UploadedByUserId, names), codes.Count > 1 ? QuestionPaperBooklets.Resolve(item.BookletCode, codes) : null);

    private static QuestionPaperApprovalResponse ToApprovalResponse(ApprovalSummary item, IReadOnlyDictionary<Guid, string> names) => new(item.Id, item.PaperId, item.VersionNo, item.ApprovedAt, NameOf(item.ApprovedByUserId, names), JsonSerializer.Deserialize<List<ApprovedQuestion>>(item.QuestionsJson, ContentOptions) ?? [], item.Source, item.AiModel, item.BookletCode);

    private sealed record PaperSummary(Guid Id, int VersionNo, string FileName, QuestionPaperFormat Format, int SizeBytes, bool IsParseable, string? ParseError, DateTime UploadedAt, Guid? UploadedByUserId, string? BookletCode);

    private sealed record ApprovalSummary(Guid Id, Guid PaperId, int VersionNo, DateTime ApprovedAt, Guid? ApprovedByUserId, string QuestionsJson, QuestionPaperParseSource Source, string? AiModel, string? BookletCode);
}
