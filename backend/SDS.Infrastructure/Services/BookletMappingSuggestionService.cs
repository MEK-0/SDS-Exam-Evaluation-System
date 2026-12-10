// İkinci kitapçık kâğıdı onaylanınca soru ve şık eşleme önerisini önce metin benzerliğiyle, eşleşmeyenler için yapay zekâyla üretir; öneriyi onaylanana kadar kayıtlı eşlemeye çevirmez.
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Application.BookletMapping;
using SDS.Application.LearningOutcomes;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class BookletMappingSuggestionService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    IAiClient aiClient,
    ILearningOutcomeService outcomeService,
    IAuditLog auditLog,
    ILogger<BookletMappingSuggestionService>? logger = null) : IBookletMappingSuggestionService, IBookletMappingSuggestionGenerator
{
    private const int MaximumPromptTextLength = 600;
    private const string CompletedMessage = "Tamamlanmış sınavın kitapçık eşleştirmesi değiştirilemez.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string SystemInstruction =
        "Sen bir ölçme-değerlendirme asistanısın. Aynı sınavın iki kitapçığındaki soruları eşle: hedef kitapçığın her sorusu için referans kitapçıktaki aynı soruyu bul "
        + "ve şıkları metinlerine göre eşle. Yalnızca sana verilen soru numaralarını kullan, listede olmayan numara ya da şık üretme. choiceMap, hedef kitapçıktaki şıkkı "
        + "referans kitapçıktaki şıkka çevirir ve A-E harflerinin tam bir permütasyonu olmalıdır (örn. A>C,B>A,C>E,D>B,E>D). Emin değilsen düşük güven ver.";
    private const string Schema =
        """
        {"type":"object","properties":{"pairs":{"type":"array","items":{"type":"object","properties":{"bookletQuestionNumber":{"type":"integer"},"referenceQuestionNumber":{"type":"integer"},"choiceMap":{"type":"string"},"confidence":{"type":"number"}},"required":["bookletQuestionNumber","referenceQuestionNumber","choiceMap","confidence"]}}},"required":["pairs"]}
        """;

    public async Task<LearningOutcomePageResponse?> GetPageAsync(Guid examId, CancellationToken cancellationToken)
    {
        var page = await outcomeService.GetExamPageAsync(examId, cancellationToken);
        if (page is null || !page.IsMultipleChoice || page.IsComplete || page.Suggestions?.Count > 0) return page;
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return page;
        var untouched = !await dbContext.BookletQuestionMappings.AnyAsync(item => item.ExamId == examId, cancellationToken)
            && !await dbContext.AuditEntries.AnyAsync(item => item.Action == AuditActions.BookletMappingSuggested && item.TargetId == examId, cancellationToken);
        if (!untouched) return page;
        var summaries = await GenerateAsync(examId, null, cancellationToken);
        return summaries.Count == 0 ? page : await outcomeService.GetExamPageAsync(examId, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> SuggestAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedMessage);
        var summaries = await GenerateAsync(examId, null, cancellationToken);
        if (summaries.Count == 0)
        {
            throw new InvalidOperationException("Eşleme önerisi için sınavda en az iki kitapçık bulunmalı ve referans kitapçık ile diğer kitapçığın sınav kâğıtları onaylanmış olmalıdır.");
        }

        return await outcomeService.GetExamPageAsync(examId, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> ApproveAsync(Guid examId, ApproveBookletSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedMessage);
        if (request.Items.Count == 0) throw new ArgumentException("Onaylanacak en az bir eşleme seçilmelidir.");
        var booklets = await dbContext.ExamBooklets
            .Where(item => item.ExamAnswerKey.ExamId == examId)
            .ToListAsync(cancellationToken);
        var referenceCode = QuestionPaperBooklets.ReferenceCode(booklets.Select(item => item.BookletCode).ToList())
            ?? throw new InvalidOperationException("Kitapçık eşleştirmesi için cevap anahtarı hazırlanmalıdır.");
        var reference = booklets.Single(item => item.BookletCode == referenceCode);
        var questionCount = await LoadOpticalQuestionCountAsync(exam, cancellationToken);
        var validated = request.Items.Select(item => Validate(item, booklets, referenceCode, questionCount)).ToList();
        if (validated.GroupBy(item => (item.Booklet.Id, item.Item.BookletQuestionNumber)).Any(group => group.Count() > 1)
            || validated.GroupBy(item => (item.Booklet.Id, item.Item.ReferenceQuestionNumber)).Any(group => group.Count() > 1))
        {
            throw new ArgumentException("Aynı soru birden fazla eşlemede kullanılamaz.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var saved = await dbContext.BookletQuestionMappings.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        foreach (var (booklet, item, choiceMap) in validated)
        {
            var displaced = saved.Where(mapping => mapping.BookletId == booklet.Id
                && (mapping.BookletQuestionNumber == item.BookletQuestionNumber || mapping.ReferenceQuestionNumber == item.ReferenceQuestionNumber)).ToList();
            dbContext.BookletQuestionMappings.RemoveRange(displaced);
            saved.RemoveAll(displaced.Contains);
            var created = new BookletQuestionMapping
            {
                Id = Guid.NewGuid(),
                ExamId = examId,
                ReferenceBookletId = reference.Id,
                BookletId = booklet.Id,
                ReferenceQuestionNumber = item.ReferenceQuestionNumber,
                BookletQuestionNumber = item.BookletQuestionNumber,
                ChoiceMap = choiceMap
            };
            dbContext.BookletQuestionMappings.Add(created);
            saved.Add(created);
            var approvedSuggestions = await dbContext.BookletMappingSuggestions
                .Where(suggestion => suggestion.ExamId == examId && suggestion.BookletId == booklet.Id && suggestion.BookletQuestionNumber == item.BookletQuestionNumber)
                .ToListAsync(cancellationToken);
            dbContext.BookletMappingSuggestions.RemoveRange(approvedSuggestions);
        }

        var codes = string.Join(",", validated.Select(item => item.Booklet.BookletCode).Distinct().OrderBy(code => code));
        await auditLog.WriteAsync(AuditActions.BookletMappingApproved, "Exam", examId, null, $"Kitapçık={codes};Eşleme={validated.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await outcomeService.GetExamPageAsync(examId, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> RejectAsync(Guid examId, RejectBookletSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedMessage);
        var code = request.BookletCode.Trim().ToUpperInvariant();
        var numbers = request.BookletQuestionNumbers;
        var rejected = await dbContext.BookletMappingSuggestions
            .Where(item => item.ExamId == examId && item.Booklet.BookletCode == code && (numbers.Count == 0 || numbers.Contains(item.BookletQuestionNumber)))
            .ToListAsync(cancellationToken);
        dbContext.BookletMappingSuggestions.RemoveRange(rejected);
        await auditLog.WriteAsync(AuditActions.BookletMappingRejected, "Exam", examId, null, $"Kitapçık={code};Reddedilen={rejected.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await outcomeService.GetExamPageAsync(examId, cancellationToken);
    }

    public async Task<IReadOnlyList<BookletSuggestionSummary>> GenerateAsync(Guid examId, string? onlyBookletCode, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || exam.Status == ExamStatus.Completed) return [];
        var booklets = await dbContext.ExamBooklets.AsNoTracking()
            .Where(item => item.ExamAnswerKey.ExamId == examId)
            .ToListAsync(cancellationToken);
        if (booklets.Count < 2) return [];
        var codes = booklets.Select(item => item.BookletCode).ToList();
        var referenceCode = QuestionPaperBooklets.ReferenceCode(codes)!;
        var approvals = await QuestionPaperBooklets.LoadLatestApprovalsAsync(dbContext, examId, codes, cancellationToken);
        if (!approvals.TryGetValue(referenceCode, out var referenceApproval)) return [];
        var reference = booklets.Single(item => item.BookletCode == referenceCode);
        var referenceQuestions = ReadQuestions(referenceApproval.QuestionsJson);
        var summaries = new List<BookletSuggestionSummary>();
        var targets = booklets
            .Where(item => item.BookletCode != referenceCode && (onlyBookletCode is null || item.BookletCode == onlyBookletCode))
            .OrderBy(item => item.BookletCode);
        foreach (var target in targets)
        {
            if (!approvals.TryGetValue(target.BookletCode, out var approval)) continue;
            summaries.Add(await GenerateForBookletAsync(exam, reference, target, referenceQuestions, ReadQuestions(approval.QuestionsJson), cancellationToken));
        }

        return summaries;
    }

    private async Task<BookletSuggestionSummary> GenerateForBookletAsync(
        Exam exam,
        ExamBooklet reference,
        ExamBooklet booklet,
        IReadOnlyList<ApprovedQuestion> referenceQuestions,
        IReadOnlyList<ApprovedQuestion> bookletQuestions,
        CancellationToken cancellationToken)
    {
        var match = BookletTextMatcher.Match(referenceQuestions, bookletQuestions);
        var drafts = match.Pairs.Select(pair => new Draft(pair.ReferenceNumber, pair.BookletNumber, pair.ChoiceMap, BookletMappingSuggestionSource.Text, Math.Min(pair.QuestionScore, pair.ChoiceScore ?? pair.QuestionScore))).ToList();
        var needsChoices = drafts.Where(item => item.ChoiceMap is null).ToList();
        var canMatchQuestions = match.UnmatchedReferenceNumbers.Count > 0 && match.UnmatchedBookletNumbers.Count > 0;
        if (aiClient.IsConfigured && (needsChoices.Count > 0 || canMatchQuestions))
        {
            var returned = await AskAiAsync(booklet.BookletCode, referenceQuestions, bookletQuestions, match, needsChoices, cancellationToken);
            ApplyAi(drafts, returned, match);
        }

        var saved = await dbContext.BookletQuestionMappings.AsNoTracking()
            .Where(item => item.ExamId == exam.Id && item.BookletId == booklet.Id)
            .ToListAsync(cancellationToken);
        var questionCount = await LoadOpticalQuestionCountAsync(exam, cancellationToken);
        drafts.RemoveAll(draft => draft.ReferenceNumber < 1 || draft.ReferenceNumber > questionCount || draft.BookletNumber < 1 || draft.BookletNumber > questionCount);
        var fresh = drafts
            .Where(draft => !saved.Any(item => item.BookletQuestionNumber == draft.BookletNumber && item.ReferenceQuestionNumber == draft.ReferenceNumber && item.ChoiceMap == draft.ChoiceMap))
            .ToList();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.BookletMappingSuggestions
            .Where(item => item.ExamId == exam.Id && item.BookletId == booklet.Id)
            .ExecuteDeleteAsync(cancellationToken);
        var now = DateTime.UtcNow;
        dbContext.BookletMappingSuggestions.AddRange(fresh.Select(draft => new BookletMappingSuggestion
        {
            Id = Guid.NewGuid(),
            ExamId = exam.Id,
            ReferenceBookletId = reference.Id,
            BookletId = booklet.Id,
            ReferenceQuestionNumber = draft.ReferenceNumber,
            BookletQuestionNumber = draft.BookletNumber,
            ChoiceMap = draft.ChoiceMap,
            Source = draft.Source,
            Confidence = Math.Round(Math.Clamp(draft.Confidence, 0m, 1m), 3),
            CreatedAt = now
        }));
        var textCount = drafts.Count(item => item.Source == BookletMappingSuggestionSource.Text);
        var aiCount = drafts.Count - textCount;
        var total = Math.Max(referenceQuestions.Count, bookletQuestions.Count);
        var unmatched = Math.Max(0, total - drafts.Count);
        await auditLog.WriteAsync(
            AuditActions.BookletMappingSuggested,
            "Exam",
            exam.Id,
            null,
            $"Kitapçık={booklet.BookletCode};Metin={textCount};YZ={aiCount};Eşleşmeyen={unmatched}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new BookletSuggestionSummary(booklet.BookletCode, total, textCount, aiCount, unmatched, BuildMessage(booklet.BookletCode, total, textCount, aiCount));
    }

    private async Task<IReadOnlyList<ReturnedPair>> AskAiAsync(
        string bookletCode,
        IReadOnlyList<ApprovedQuestion> referenceQuestions,
        IReadOnlyList<ApprovedQuestion> bookletQuestions,
        TextMatchResult match,
        IReadOnlyList<Draft> needsChoices,
        CancellationToken cancellationToken)
    {
        var referenceNumbers = match.UnmatchedReferenceNumbers.Concat(needsChoices.Select(item => item.ReferenceNumber)).ToHashSet();
        var bookletNumbers = match.UnmatchedBookletNumbers.Concat(needsChoices.Select(item => item.BookletNumber)).ToHashSet();
        var prompt = new StringBuilder();
        prompt.AppendLine("Referans kitapçık soruları:");
        prompt.Append(Format(referenceQuestions.Where(item => referenceNumbers.Contains(item.Number)), "R"));
        prompt.AppendLine($"\n{bookletCode} kitapçığı soruları:");
        prompt.Append(Format(bookletQuestions.Where(item => bookletNumbers.Contains(item.Number)), bookletCode));
        if (needsChoices.Count > 0)
        {
            prompt.AppendLine("\nSoru eşleşmesi kesin olan, yalnızca şık eşlemesi istenen çiftler (referenceQuestionNumber değişmemeli):");
            foreach (var draft in needsChoices) prompt.AppendLine($"{bookletCode}{draft.BookletNumber} = R{draft.ReferenceNumber}");
        }

        try
        {
            var json = await aiClient.GenerateJsonAsync(new AiJsonRequest(SystemInstruction, prompt.ToString(), Schema), cancellationToken);
            var response = JsonSerializer.Deserialize<ReturnedResponse>(json, JsonOptions);
            return response?.Pairs ?? [];
        }
        catch (Exception exception) when (exception is AiClientException or JsonException)
        {
            logger?.LogWarning("Yapay zekâ kitapçık eşleme önerisi alınamadı: Model={Model}; Kitapçık={Booklet}", aiClient.ModelName, bookletCode);
            return [];
        }
    }

    private static void ApplyAi(List<Draft> drafts, IReadOnlyList<ReturnedPair> returned, TextMatchResult match)
    {
        var pending = drafts.Where(item => item.ChoiceMap is null).ToDictionary(item => item.BookletNumber);
        var freeReference = match.UnmatchedReferenceNumbers.ToHashSet();
        var freeBooklet = match.UnmatchedBookletNumbers.ToHashSet();
        foreach (var pair in returned)
        {
            var map = string.IsNullOrWhiteSpace(pair.ChoiceMap) ? null : ChoiceMapping.TryParse(pair.ChoiceMap);
            if (!string.IsNullOrWhiteSpace(pair.ChoiceMap) && map is null) continue;
            var confidence = Math.Clamp(pair.Confidence, 0m, 1m);
            if (pending.TryGetValue(pair.BookletQuestionNumber, out var existing))
            {
                if (pair.ReferenceQuestionNumber != existing.ReferenceNumber || map is null) continue;
                existing.ChoiceMap = ChoiceMapping.Format(map);
                existing.Source = BookletMappingSuggestionSource.Ai;
                existing.Confidence = Math.Min(existing.Confidence, confidence);
                pending.Remove(pair.BookletQuestionNumber);
                continue;
            }

            if (!freeBooklet.Contains(pair.BookletQuestionNumber) || !freeReference.Contains(pair.ReferenceQuestionNumber)) continue;
            freeBooklet.Remove(pair.BookletQuestionNumber);
            freeReference.Remove(pair.ReferenceQuestionNumber);
            drafts.Add(new Draft(pair.ReferenceQuestionNumber, pair.BookletQuestionNumber, map is null ? null : ChoiceMapping.Format(map), BookletMappingSuggestionSource.Ai, confidence));
        }
    }

    private static string Format(IEnumerable<ApprovedQuestion> questions, string prefix)
    {
        var builder = new StringBuilder();
        foreach (var question in questions.OrderBy(item => item.Number))
        {
            builder.AppendLine($"{prefix}{question.Number}: {Shorten(question.Text)}");
            foreach (var option in question.Options.OrderBy(item => item.Label)) builder.AppendLine($"  {option.Label}) {Shorten(option.Text)}");
        }

        return builder.ToString();
    }

    private static string Shorten(string? text)
    {
        var clean = BookletTextMatcher.FirstChars(text, MaximumPromptTextLength);
        return clean.Length == 0 ? "(metin yok)" : clean;
    }

    private static List<ApprovedQuestion> ReadQuestions(string json)
    {
        return JsonSerializer.Deserialize<List<ApprovedQuestion>>(json, JsonOptions) ?? [];
    }

    private static (ExamBooklet Booklet, ApproveBookletSuggestionItem Item, string? ChoiceMap) Validate(
        ApproveBookletSuggestionItem item,
        IReadOnlyCollection<ExamBooklet> booklets,
        string referenceCode,
        int questionCount)
    {
        var code = item.BookletCode.Trim().ToUpperInvariant();
        var booklet = booklets.FirstOrDefault(candidate => candidate.BookletCode == code) ?? throw new ArgumentException("Kitapçık bulunamadı.");
        if (code == referenceCode) throw new ArgumentException("Referans kitapçık için eşleştirme yapılamaz.");
        if (item.ReferenceQuestionNumber < 1 || item.ReferenceQuestionNumber > questionCount || item.BookletQuestionNumber < 1 || item.BookletQuestionNumber > questionCount)
        {
            throw new ArgumentException("Kitapçık soru eşleştirmesi geçerli soru aralığında olmalıdır.");
        }

        return (booklet, item, ChoiceMapping.Normalize(item.ChoiceMap));
    }

    private async Task<int> LoadOpticalQuestionCountAsync(Exam exam, CancellationToken cancellationToken)
    {
        var key = await dbContext.ExamAnswerKeys.AsNoTracking()
            .Include(item => item.Questions)
            .SingleOrDefaultAsync(item => item.ExamId == exam.Id, cancellationToken);
        return key is null ? 0 : MixedExamState.OpticalQuestionCount(exam, key);
    }

    private async Task<Exam?> GetEditableExamAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        return await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken) ? exam : null;
    }

    private static string BuildMessage(string code, int total, int text, int ai)
    {
        return $"{code} kitapçığı kâğıdı onaylandı: {total} sorudan {text}{Suffix(text)} metinle, {ai}{Suffix(ai)} yapay zekâ ile eşleşti. Eşleştirme adımında kontrol edip onaylayın.";
    }

    private static string Suffix(int number)
    {
        var tens = new[] { 'ı', 'u', 'i', 'u', 'ı', 'i', 'ı', 'i', 'i', 'ı' };
        var ones = new[] { 'ı', 'i', 'i', 'ü', 'ü', 'i', 'ı', 'i', 'i', 'u' };
        char vowel;
        if (number % 10 != 0) vowel = ones[number % 10];
        else if (number % 100 != 0) vowel = tens[number / 10 % 10];
        else vowel = number == 0 ? 'ı' : 'ü';
        return $"'{vowel}";
    }

    private sealed class Draft(int referenceNumber, int bookletNumber, string? choiceMap, BookletMappingSuggestionSource source, decimal confidence)
    {
        public int ReferenceNumber { get; } = referenceNumber;
        public int BookletNumber { get; } = bookletNumber;
        public string? ChoiceMap { get; set; } = choiceMap;
        public BookletMappingSuggestionSource Source { get; set; } = source;
        public decimal Confidence { get; set; } = confidence;
    }

    private sealed record ReturnedResponse(List<ReturnedPair>? Pairs);

    private sealed record ReturnedPair(int BookletQuestionNumber, int ReferenceQuestionNumber, string? ChoiceMap, decimal Confidence);
}
