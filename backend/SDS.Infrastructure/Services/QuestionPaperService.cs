// Sınavın sürümlü soru kâğıtlarını saklar, ayrıştırma önizlemesi üretir ve kullanıcının onayladığı soruları kaydeder.
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class QuestionPaperService(SdsDbContext dbContext, IAccessPolicy accessPolicy, ICurrentUser currentUser, IQuestionPaperParser parser, IAuditLog auditLog) : IQuestionPaperService
{
    private const int MaximumQuestionCount = 200;
    private const int MaximumFileNameLength = 200;
    private const string OptionLetters = "ABCDE";
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);

    public async Task<QuestionPaperPreviewResponse?> UploadAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınav için sınav kağıdı yüklenemez.");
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
        await auditLog.WriteAsync(AuditActions.QuestionPaperUploaded, "Exam", examId, null, $"VersionNo={versionNo};File={safeName}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var names = await LoadUserNamesAsync([paper.UploadedByUserId], cancellationToken);
        return new QuestionPaperPreviewResponse(ToResponse(ToSummary(paper), names), result);
    }

    public async Task<QuestionPaperListResponse?> ListAsync(Guid examId, CancellationToken cancellationToken)
    {
        if (await GetExamAsync(examId, false, cancellationToken) is null) return null;
        var papers = await Summaries(dbContext.QuestionPaperVersions.AsNoTracking().Where(item => item.ExamId == examId))
            .ToListAsync(cancellationToken);
        var approval = await dbContext.QuestionPaperApprovals
            .AsNoTracking()
            .Where(item => item.QuestionPaperVersion.ExamId == examId)
            .OrderByDescending(item => item.ApprovedAt)
            .Select(item => new ApprovalSummary(item.Id, item.QuestionPaperVersionId, item.QuestionPaperVersion.VersionNo, item.ApprovedAt, item.ApprovedByUserId, item.QuestionsJson, item.Source, item.AiModel))
            .FirstOrDefaultAsync(cancellationToken);
        var userIds = papers.Select(item => item.UploadedByUserId).Append(approval?.ApprovedByUserId).ToList();
        var names = await LoadUserNamesAsync(userIds, cancellationToken);
        return new QuestionPaperListResponse(
            papers.OrderByDescending(item => item.VersionNo).Select(item => ToResponse(item, names)).ToList(),
            approval is null ? null : ToApprovalResponse(approval, names));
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
        return new QuestionPaperPreviewResponse(ToResponse(ToSummary(paper), names), result);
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
        await auditLog.WriteAsync(AuditActions.QuestionPaperApproved, "Exam", examId, null, $"VersionNo={paper.VersionNo};Questions={questions.Count};Source={source}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        var names = await LoadUserNamesAsync([approval.ApprovedByUserId], cancellationToken);
        return ToApprovalResponse(new ApprovalSummary(approval.Id, paperId, paper.VersionNo, approval.ApprovedAt, approval.ApprovedByUserId, approval.QuestionsJson, source, model), names);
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

    private static IQueryable<PaperSummary> Summaries(IQueryable<QuestionPaperVersion> query) => query.Select(item => new PaperSummary(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, item.UploadedByUserId));

    private static PaperSummary ToSummary(QuestionPaperVersion item) => new(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, item.UploadedByUserId);

    private async Task<Dictionary<Guid, string>> LoadUserNamesAsync(IReadOnlyCollection<Guid?> ids, CancellationToken cancellationToken)
    {
        var userIds = ids.Where(item => item.HasValue).Select(item => item!.Value).Distinct().ToList();
        return await dbContext.Users.AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.DisplayName, cancellationToken);
    }

    private static string NameOf(Guid? userId, IReadOnlyDictionary<Guid, string> names) => userId.HasValue && names.TryGetValue(userId.Value, out var name) ? name : string.Empty;

    private static QuestionPaperResponse ToResponse(PaperSummary item, IReadOnlyDictionary<Guid, string> names) => new(item.Id, item.VersionNo, item.FileName, item.Format, item.SizeBytes, item.IsParseable, item.ParseError, item.UploadedAt, NameOf(item.UploadedByUserId, names));

    private static QuestionPaperApprovalResponse ToApprovalResponse(ApprovalSummary item, IReadOnlyDictionary<Guid, string> names) => new(item.Id, item.PaperId, item.VersionNo, item.ApprovedAt, NameOf(item.ApprovedByUserId, names), JsonSerializer.Deserialize<List<ApprovedQuestion>>(item.QuestionsJson, ContentOptions) ?? [], item.Source, item.AiModel);

    private sealed record PaperSummary(Guid Id, int VersionNo, string FileName, QuestionPaperFormat Format, int SizeBytes, bool IsParseable, string? ParseError, DateTime UploadedAt, Guid? UploadedByUserId);

    private sealed record ApprovalSummary(Guid Id, Guid PaperId, int VersionNo, DateTime ApprovedAt, Guid? ApprovedByUserId, string QuestionsJson, QuestionPaperParseSource Source, string? AiModel);
}
