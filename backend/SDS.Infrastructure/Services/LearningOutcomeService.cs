// Öğrenme çıktısı, kitapçık eşleştirmesi ve sınav tamamlama işlemlerini yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.BookletMapping;
using SDS.Application.LearningOutcomes;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class LearningOutcomeService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog auditLog, IGradingPolicyReader? policyReader = null, ICurrentUser? currentUser = null) : ILearningOutcomeService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<IReadOnlyCollection<LearningOutcomeResponse>?> GetCourseOutcomesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var versionId = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.OutcomeSetVersionId).SingleOrDefaultAsync(cancellationToken);
        var outcomes = await LoadVersionOutcomesAsync(versionId, cancellationToken);
        return outcomes.Select(item => ToResponse(item, courseId)).ToList();
    }

    public async Task<LearningOutcomeResponse?> CreateOutcomeAsync(Guid courseId, CreateLearningOutcomeRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanEditCourseAsync(courseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOutcomesEditableAsync(dbContext, courseId, cancellationToken);
        var description = request.Description.Trim();
        if (description.Length == 0) throw new ArgumentException("Öğrenme çıktısı açıklaması boş bırakılamaz.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var course = await dbContext.Courses.SingleAsync(item => item.Id == courseId, cancellationToken);
        var previous = await LoadVersionOutcomesAsync(course.OutcomeSetVersionId, cancellationToken);
        if (previous.Any(item => item.Description == description)) throw new InvalidOperationException("Bu öğrenme çıktısı aynı ders için zaten kayıtlı.");
        var order = previous.Count == 0 ? 1 : previous.Max(item => item.DisplayOrder) + 1;
        var drafts = previous.Select(item => new OutcomeDraft(item.Code, item.Description, item.DisplayOrder)).ToList();
        drafts.Add(new OutcomeDraft(NextCode(previous, order), description, order));
        var version = await CatalogLinker.AddVersionAsync(dbContext, course.CatalogCourseId, drafts, LearningOutcomeSource.Manual, currentUser?.Get().Id, cancellationToken);
        var copies = version.Outcomes.ToDictionary(item => item.Code);
        await MoveDraftMappingsAsync(courseId, previous.ToDictionary(item => item.Id, item => copies[item.Code].Id), cancellationToken);
        var previousVersionId = course.OutcomeSetVersionId;
        course.OutcomeSetVersionId = version.Id;
        course.UpdatedAt = DateTime.UtcNow;
        await auditLog.WriteAsync(AuditActions.LearningOutcomeAdded, "Course", courseId, previousVersionId?.ToString(), version.Id.ToString(), null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(version.Outcomes.Single(item => item.Description == description), courseId);
    }

    private static string NextCode(IReadOnlyCollection<LearningOutcome> previous, int order)
    {
        var used = previous.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
        var number = order;
        while (used.Contains($"D.Ö.Ç.{number}")) number++;
        return $"D.Ö.Ç.{number}";
    }

    private async Task MoveDraftMappingsAsync(Guid courseId, IReadOnlyDictionary<Guid, Guid> replacements, CancellationToken cancellationToken)
    {
        if (replacements.Count == 0) return;
        var previousIds = replacements.Keys.ToList();
        var links = await dbContext.QuestionLearningOutcomes
            .Where(item => item.Exam.CourseId == courseId && item.Exam.Status != ExamStatus.Completed && previousIds.Contains(item.LearningOutcomeId))
            .ToListAsync(cancellationToken);
        foreach (var link in links) link.LearningOutcomeId = replacements[link.LearningOutcomeId];
    }

    private async Task<List<LearningOutcome>> LoadVersionOutcomesAsync(Guid? versionId, CancellationToken cancellationToken)
    {
        if (versionId is null) return [];
        return await dbContext.LearningOutcomes.AsNoTracking()
            .Where(item => item.SetVersionId == versionId.Value)
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Code)
            .ToListAsync(cancellationToken);
    }

    private async Task<Guid?> GetExamVersionIdAsync(Exam exam, CancellationToken cancellationToken)
    {
        if (exam.Status == ExamStatus.Completed)
        {
            var mapped = await dbContext.QuestionLearningOutcomes.AsNoTracking()
                .Where(item => item.ExamId == exam.Id)
                .Select(item => (Guid?)item.LearningOutcome.SetVersionId)
                .FirstOrDefaultAsync(cancellationToken);
            if (mapped.HasValue) return mapped;
        }
        return exam.Course.OutcomeSetVersionId;
    }

    private static LearningOutcomeResponse ToResponse(LearningOutcome outcome, Guid courseId)
    {
        return new LearningOutcomeResponse(outcome.Id, courseId, outcome.Description, outcome.DisplayOrder, outcome.CreatedAt, outcome.Code);
    }

    public async Task<LearningOutcomePageResponse?> GetExamPageAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await LoadExamAsync(examId, false, cancellationToken);
        return exam is null ? null : await BuildPageAsync(exam, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> SaveBookletMappingsAsync(Guid examId, SaveBookletQuestionMappingsRequest request, CancellationToken cancellationToken)
    {
        var exam = await LoadExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedBookletMessage);
        ValidateBookletMappings(exam, request);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.BookletQuestionMappings.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        dbContext.BookletQuestionMappings.RemoveRange(existing);
        dbContext.BookletQuestionMappings.AddRange(request.Mappings.SelectMany(item => item.Items.Select(mapping => new BookletQuestionMapping { Id = Guid.NewGuid(), ExamId = examId, ReferenceBookletId = exam.AnswerKey!.Booklets.Single(booklet => booklet.BookletCode == item.ReferenceBookletCode).Id, BookletId = exam.AnswerKey.Booklets.Single(booklet => booklet.BookletCode == item.BookletCode).Id, ReferenceQuestionNumber = mapping.ReferenceQuestionNumber, BookletQuestionNumber = mapping.BookletQuestionNumber, ChoiceMap = ChoiceMapping.Normalize(mapping.ChoiceMap) })));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await BuildPageAsync(exam, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> ApplyReverseMappingAsync(Guid examId, ReverseBookletMappingRequest request, CancellationToken cancellationToken)
    {
        var exam = await LoadExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedBookletMessage);
        if (exam.EvaluationType == EvaluationType.OpenEnded || exam.AnswerKey is null) throw new InvalidOperationException("Kitapçık eşleştirmesi için çoktan seçmeli sınavın cevap anahtarı hazırlanmalıdır.");
        var referenceCode = GetReferenceBookletCode(exam.AnswerKey);
        var code = request.BookletCode.Trim().ToUpperInvariant();
        var booklet = exam.AnswerKey.Booklets.FirstOrDefault(item => item.BookletCode == code);
        if (booklet is null) throw new ArgumentException("Kitapçık bulunamadı.");
        if (code == referenceCode) throw new ArgumentException("Referans kitapçık için eşleştirme yapılamaz.");
        var count = MixedExamState.OpticalQuestionCount(exam, exam.AnswerKey);
        var reference = exam.AnswerKey.Booklets.Single(item => item.BookletCode == referenceCode);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.BookletQuestionMappings.Where(item => item.ExamId == examId && item.BookletId == booklet.Id).ToListAsync(cancellationToken);
        dbContext.BookletQuestionMappings.RemoveRange(existing);
        dbContext.BookletQuestionMappings.AddRange(Enumerable.Range(1, count).Select(number => new BookletQuestionMapping { Id = Guid.NewGuid(), ExamId = examId, ReferenceBookletId = reference.Id, BookletId = booklet.Id, ReferenceQuestionNumber = number, BookletQuestionNumber = count - number + 1 }));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await BuildPageAsync(exam, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> SaveOutcomeMappingsAsync(Guid examId, SaveLearningOutcomeMappingsRequest request, CancellationToken cancellationToken)
    {
        var exam = await LoadExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın öğrenme çıktısı ilişkileri değiştirilemez.");
        var links = await ResolveOutcomeLinksAsync(exam, request, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.QuestionLearningOutcomes.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        dbContext.QuestionLearningOutcomes.RemoveRange(existing);
        AddOutcomeLinks(exam, links);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await BuildPageAsync(exam, cancellationToken);
    }

    public async Task<LearningOutcomePageResponse?> CompleteExamAsync(Guid examId, CompleteExamRequest request, CancellationToken cancellationToken)
    {
        var exam = await LoadExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        if (exam.Status == ExamStatus.Completed) return await BuildPageAsync(exam, cancellationToken);
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        await EnsureNoPendingCancellationSuggestionsAsync(examId, cancellationToken);
        await ValidatePreviousStepsAsync(exam, cancellationToken);
        if (exam.EvaluationType != EvaluationType.OpenEnded) ValidateBookletMappings(exam, request.BookletMappings);
        var links = await ResolveOutcomeLinksAsync(exam, request.LearningOutcomeMappings, cancellationToken);
        var outcomes = await LoadVersionOutcomesAsync(exam.Course.OutcomeSetVersionId, cancellationToken);
        if (outcomes.Count == 0) throw new InvalidOperationException("Sınavı tamamlamak için en az bir öğrenme çıktısı eklemelisiniz.");
        if (request.LearningOutcomeMappings.Mappings.All(item => item.QuestionNumbers.Count == 0)) throw new InvalidOperationException("Sınavı tamamlamak için en az bir soru-öğrenme çıktısı ilişkisi kaydetmelisiniz.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var oldBookletMappings = await dbContext.BookletQuestionMappings.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var oldOutcomeMappings = await dbContext.QuestionLearningOutcomes.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        dbContext.BookletQuestionMappings.RemoveRange(oldBookletMappings);
        dbContext.BookletMappingSuggestions.RemoveRange(await dbContext.BookletMappingSuggestions.Where(item => item.ExamId == examId).ToListAsync(cancellationToken));
        dbContext.QuestionLearningOutcomes.RemoveRange(oldOutcomeMappings);
        dbContext.BookletQuestionMappings.AddRange(request.BookletMappings.Mappings.SelectMany(item => item.Items.Select(mapping => new BookletQuestionMapping { Id = Guid.NewGuid(), ExamId = examId, ReferenceBookletId = exam.AnswerKey!.Booklets.Single(booklet => booklet.BookletCode == item.ReferenceBookletCode).Id, BookletId = exam.AnswerKey.Booklets.Single(booklet => booklet.BookletCode == item.BookletCode).Id, ReferenceQuestionNumber = mapping.ReferenceQuestionNumber, BookletQuestionNumber = mapping.BookletQuestionNumber, ChoiceMap = ChoiceMapping.Normalize(mapping.ChoiceMap) })));
        AddOutcomeLinks(exam, links);
        exam.Status = ExamStatus.Completed;
        var finalizedCount = await FinalizeResultsAsync(exam, cancellationToken);
        await auditLog.WriteAsync(AuditActions.ExamCompleted, "Exam", examId, ExamStatus.Draft.ToString(), ExamStatus.Completed.ToString(), null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await BuildPageAsync(exam, cancellationToken);
    }

    private const string CompletedBookletMessage = "Tamamlanmış sınavın kitapçık soru eşleştirmesi değiştirilemez.";

    private async Task<int> FinalizeResultsAsync(Exam exam, CancellationToken cancellationToken)
    {
        var policy = await policies.GetForCourseAsync(exam.CourseId, cancellationToken);
        var answerKeyVersionId = await dbContext.ExamAnswerKeyVersions.AsNoTracking()
            .Where(item => item.ExamId == exam.Id)
            .OrderByDescending(item => item.VersionNo)
            .Select(item => (Guid?)item.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var results = await dbContext.ExamResults.Include(item => item.Adjustments).Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        if (exam.EvaluationType == EvaluationType.OpenEnded && exam.AnswerKey is not null)
        {
            foreach (var result in results) OpenEndedResultScoring.CompleteMissingScale(result, exam.AnswerKey.MaximumScore);
        }
        var finalizedAt = DateTime.UtcNow;
        foreach (var result in results) ResultFinalizer.Finalize(result, policy, answerKeyVersionId, finalizedAt);
        return results.Count;
    }

    private async Task<Exam?> LoadExamAsync(Guid examId, bool edit, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.Include(item => item.Course).Include(item => item.AnswerKey!).ThenInclude(item => item.Booklets).ThenInclude(item => item.Questions).ThenInclude(item => item.ExamQuestion).Include(item => item.AnswerKey!).ThenInclude(item => item.Questions).SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        var allowed = edit
            ? await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)
            : await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken);
        return allowed ? exam : null;
    }

    private async Task<LearningOutcomePageResponse> BuildPageAsync(Exam exam, CancellationToken cancellationToken)
    {
        var outcomes = await LoadVersionOutcomesAsync(await GetExamVersionIdAsync(exam, cancellationToken), cancellationToken);
        var questionCount = exam.AnswerKey?.QuestionCount ?? 0;
        var mappings = await dbContext.BookletQuestionMappings.AsNoTracking().Where(item => item.ExamId == exam.Id).Include(item => item.ReferenceBooklet).Include(item => item.Booklet).ToListAsync(cancellationToken);
        var outcomeMappings = await dbContext.QuestionLearningOutcomes.AsNoTracking().Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        var referenceCode = exam.AnswerKey is null || exam.AnswerKey.Booklets.Count == 0 ? "A" : GetReferenceBookletCode(exam.AnswerKey);
        var bookletResponses = exam.AnswerKey?.Booklets.Where(item => item.BookletCode != referenceCode).OrderBy(item => item.BookletCode).Select(booklet => new BookletQuestionMappingResponse(referenceCode, booklet.BookletCode, BuildMappingItems(booklet, mappings))).ToList() ?? [];
        var suggestions = await LoadSuggestionsAsync(exam.Id, cancellationToken);
        var texts = await LoadQuestionTextsAsync(exam, cancellationToken);
        var warnings = BuildChoiceWarnings(exam, referenceCode, mappings, suggestions);
        var outcomeResponses = BuildOutcomeResponses(exam, outcomeMappings);
        return new LearningOutcomePageResponse(outcomes.Select(item => ToResponse(item, exam.CourseId)).ToList(), bookletResponses, outcomeResponses, questionCount, exam.EvaluationType != EvaluationType.OpenEnded, exam.Status == ExamStatus.Completed, exam.EvaluationType == EvaluationType.OpenEnded || exam.AnswerKey is null ? 0 : MixedExamState.OpticalQuestionCount(exam, exam.AnswerKey), suggestions.Select(ToSuggestionResponse).ToList(), texts, warnings, suggestions.Count == 0 ? await BuildSuggestionNoteAsync(exam, cancellationToken) : null);
    }

    private static IReadOnlyCollection<BookletQuestionMappingItem> BuildMappingItems(ExamBooklet booklet, IReadOnlyCollection<BookletQuestionMapping> mappings)
    {
        var stored = mappings.Where(item => item.BookletId == booklet.Id).OrderBy(item => item.ReferenceQuestionNumber).Select(item => new BookletQuestionMappingItem(item.ReferenceQuestionNumber, item.BookletQuestionNumber, item.ChoiceMap)).ToList();
        var defaults = booklet.Questions.OrderBy(item => item.ExamQuestion.CanonicalQuestionNumber).Select(item => new BookletQuestionMappingItem(item.ExamQuestion.CanonicalQuestionNumber, item.DisplayQuestionNumber)).ToList();
        if (stored.Count == 0) return defaults;
        var usedReference = stored.Select(item => item.ReferenceQuestionNumber).ToHashSet();
        var usedBooklet = stored.Select(item => item.BookletQuestionNumber).ToHashSet();
        var filled = defaults.Where(item => !usedReference.Contains(item.ReferenceQuestionNumber) && !usedBooklet.Contains(item.BookletQuestionNumber));
        return stored.Concat(filled).OrderBy(item => item.ReferenceQuestionNumber).ToList();
    }

    private async Task<List<BookletMappingSuggestion>> LoadSuggestionsAsync(Guid examId, CancellationToken cancellationToken)
    {
        return await dbContext.BookletMappingSuggestions.AsNoTracking()
            .Where(item => item.ExamId == examId)
            .Include(item => item.Booklet)
            .Include(item => item.ReferenceBooklet)
            .OrderBy(item => item.Booklet.BookletCode)
            .ThenBy(item => item.ReferenceQuestionNumber)
            .ToListAsync(cancellationToken);
    }

    private static BookletMappingSuggestionResponse ToSuggestionResponse(BookletMappingSuggestion item)
    {
        return new BookletMappingSuggestionResponse(item.Booklet.BookletCode, item.ReferenceBooklet.BookletCode, item.ReferenceQuestionNumber, item.BookletQuestionNumber, item.ChoiceMap, item.Source.ToString(), item.Confidence);
    }

    private async Task<string?> BuildSuggestionNoteAsync(Exam exam, CancellationToken cancellationToken)
    {
        if (exam.EvaluationType == EvaluationType.OpenEnded || exam.Status == ExamStatus.Completed) return null;
        var codes = exam.AnswerKey?.Booklets.Select(item => item.BookletCode).ToList() ?? [];
        var paperCodes = await dbContext.QuestionPaperVersions.AsNoTracking()
            .Where(item => item.ExamId == exam.Id && item.BookletCode != null)
            .Select(item => item.BookletCode!)
            .Distinct()
            .ToListAsync(cancellationToken);
        var undefined = paperCodes.Where(code => !codes.Contains(code)).OrderBy(code => code).ToList();
        if (undefined.Count > 0) return $"Cevap anahtarında {string.Join(", ", undefined)} kitapçığı tanımlı değil.";
        if (codes.Count < 2) return "Cevap anahtarında ikinci kitapçık tanımlı değil.";
        var approvals = await QuestionPaperBooklets.LoadLatestApprovalsAsync(dbContext, exam.Id, codes, cancellationToken);
        var referenceCode = QuestionPaperBooklets.ReferenceCode(codes);
        var missing = codes.Where(code => !approvals.ContainsKey(code)).OrderBy(code => code == referenceCode ? 0 : 1).ThenBy(code => code).ToList();
        if (missing.Count == 0) return null;
        return string.Join(" ", missing.Select(code => $"{code} kitapçığının sınav kâğıdı onaylanmamış."));
    }

    private async Task<IReadOnlyCollection<BookletQuestionTextResponse>> LoadQuestionTextsAsync(Exam exam, CancellationToken cancellationToken)
    {
        if (exam.AnswerKey is null || exam.AnswerKey.Booklets.Count < 2) return [];
        var codes = exam.AnswerKey.Booklets.Select(item => item.BookletCode).ToList();
        var approvals = await QuestionPaperBooklets.LoadLatestApprovalsAsync(dbContext, exam.Id, codes, cancellationToken);
        var texts = new List<BookletQuestionTextResponse>();
        foreach (var code in codes.OrderBy(item => item))
        {
            if (!approvals.TryGetValue(code, out var approval)) continue;
            var questions = System.Text.Json.JsonSerializer.Deserialize<List<ApprovedQuestion>>(approval.QuestionsJson, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) ?? [];
            texts.AddRange(questions.Where(item => !string.IsNullOrWhiteSpace(item.Text)).Select(item => new BookletQuestionTextResponse(code, item.Number, BookletTextMatcher.FirstChars(item.Text, 80))));
        }

        return texts;
    }

    private static IReadOnlyCollection<string> BuildChoiceWarnings(Exam exam, string referenceCode, IReadOnlyCollection<BookletQuestionMapping> mappings, IReadOnlyCollection<BookletMappingSuggestion> suggestions)
    {
        var answerKey = exam.AnswerKey;
        if (answerKey is null) return [];
        var reference = answerKey.Booklets.FirstOrDefault(item => item.BookletCode == referenceCode);
        if (reference is null) return [];
        var warnings = new List<string>();
        var entries = mappings
            .Where(item => item.ChoiceMap is not null)
            .Select(item => (item.BookletId, item.ReferenceQuestionNumber, item.BookletQuestionNumber, item.ChoiceMap, IsSuggestion: false))
            .Concat(suggestions.Where(item => item.ChoiceMap is not null).Select(item => (item.BookletId, item.ReferenceQuestionNumber, item.BookletQuestionNumber, item.ChoiceMap, IsSuggestion: true)));
        foreach (var entry in entries.OrderBy(item => item.BookletId).ThenBy(item => item.BookletQuestionNumber))
        {
            var booklet = answerKey.Booklets.FirstOrDefault(item => item.Id == entry.BookletId);
            var map = ChoiceMapping.TryParse(entry.ChoiceMap);
            var question = booklet?.Questions.FirstOrDefault(item => item.DisplayQuestionNumber == entry.BookletQuestionNumber);
            var referenceQuestion = reference.Questions.FirstOrDefault(item => item.ExamQuestion.CanonicalQuestionNumber == entry.ReferenceQuestionNumber);
            if (booklet is null || map is null || question is null || referenceQuestion is null) continue;
            var expected = SplitAnswers(referenceQuestion.AcceptedAnswers);
            var actual = ChoiceMapping.TranslateAccepted(SplitAnswers(question.AcceptedAnswers), map);
            if (expected.SetEquals(actual)) continue;
            var suffix = entry.IsSuggestion ? " Öneriyi onaylamadan önce kontrol edin." : string.Empty;
            warnings.Add($"{booklet.BookletCode} kitapçığı {entry.BookletQuestionNumber}. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor.{suffix}");
        }

        return warnings;
    }

    private static HashSet<string> SplitAnswers(string accepted)
    {
        return accepted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(item => item.ToUpperInvariant()).ToHashSet();
    }

    private static string GetReferenceBookletCode(ExamAnswerKey answerKey)
    {
        return answerKey.Booklets.FirstOrDefault(item => item.BookletCode == "A")?.BookletCode ?? answerKey.Booklets.OrderBy(item => item.BookletCode).First().BookletCode;
    }

    private async Task EnsureNoPendingCancellationSuggestionsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var pending = await dbContext.QuestionCancellationSuggestions.AsNoTracking().Where(item => item.ExamId == examId && item.Status == CancellationSuggestionStatus.Pending).OrderBy(item => item.TargetBookletCode).ThenBy(item => item.TargetQuestionNumber).ToListAsync(cancellationToken);
        if (pending.Count == 0) return;
        var list = string.Join(", ", pending.Select(item => $"{item.TargetBookletCode} kitapçığı {item.TargetQuestionNumber}. soru"));
        throw new InvalidOperationException($"Sınav tamamlanamaz: bekleyen soru iptal önerileri var ({list}). Her öneriyi onaylayın veya reddedin.");
    }

    private void ValidateBookletMappings(Exam exam, SaveBookletQuestionMappingsRequest request)
    {
        if (exam.EvaluationType == EvaluationType.OpenEnded || exam.AnswerKey is null) throw new InvalidOperationException("Kitapçık eşleştirmesi için çoktan seçmeli sınavın cevap anahtarı hazırlanmalıdır.");
        var booklets = exam.AnswerKey.Booklets.ToList();
        if (booklets.Count <= 1) return;
        var reference = booklets.FirstOrDefault(item => item.BookletCode == "A")?.BookletCode ?? booklets.OrderBy(item => item.BookletCode).First().BookletCode;
        if (request.Mappings.Count != booklets.Count - 1 || request.Mappings.Select(item => item.BookletCode).Distinct().Count() != request.Mappings.Count) throw new ArgumentException("Her referans dışı kitapçık için eşleştirme yapılmalıdır.");
        var questionCount = MixedExamState.OpticalQuestionCount(exam, exam.AnswerKey);
        foreach (var mapping in request.Mappings)
        {
            if (mapping.ReferenceBookletCode != reference || mapping.BookletCode == reference || !booklets.Any(item => item.BookletCode == mapping.BookletCode)) throw new ArgumentException("Kitapçık soru eşleştirmesi geçersiz.");
            if (mapping.Items.Count != questionCount) throw new ArgumentException("Kitapçık soru eşleştirmesi tüm sorular için yapılmalıdır.");
            foreach (var item in mapping.Items) ChoiceMapping.Normalize(item.ChoiceMap);
            var values = mapping.Items.Select(item => item.BookletQuestionNumber).ToList();
            if (mapping.Items.Select(item => item.ReferenceQuestionNumber).Distinct().Count() != questionCount || values.Distinct().Count() != questionCount || values.Any(item => item < 1 || item > questionCount) || mapping.Items.Any(item => item.ReferenceQuestionNumber < 1 || item.ReferenceQuestionNumber > questionCount)) throw new ArgumentException("Kitapçık soruları tekrar edemez ve geçerli soru aralığında olmalıdır.");
        }
    }

    private async Task<IReadOnlyList<OutcomeShareLink>> ResolveOutcomeLinksAsync(Exam exam, SaveLearningOutcomeMappingsRequest request, CancellationToken cancellationToken)
    {
        var outcomeIds = (await LoadVersionOutcomesAsync(exam.Course.OutcomeSetVersionId, cancellationToken)).Select(item => item.Id).ToHashSet();
        if (exam.AnswerKey is null) throw new InvalidOperationException("Öğrenme çıktısı ilişkileri için sınav soruları tanımlanmalıdır.");
        if (request.Mappings.Any(item => !outcomeIds.Contains(item.LearningOutcomeId) || item.QuestionNumbers.Any(number => number < 1 || number > exam.AnswerKey.QuestionCount))) throw new ArgumentException("Öğrenme çıktısı-soru ilişkisi geçersiz.");
        if (request.Mappings.Any(item => item.Shares.Any(share => !item.QuestionNumbers.Contains(share.QuestionNumber)) || item.Shares.Select(share => share.QuestionNumber).Distinct().Count() != item.Shares.Count))
            throw new ArgumentException("Puan payları yalnızca ilişkilendirilen sorular için ve soru başına bir kez girilebilir.");
        var entries = request.Mappings
            .SelectMany(item => item.QuestionNumbers.Distinct().Select(number => new OutcomeShareEntry(
                item.LearningOutcomeId,
                number,
                item.Shares.SingleOrDefault(share => share.QuestionNumber == number)?.SharePercent)))
            .ToList();
        return OutcomeShareRules.Resolve(entries);
    }

    private void AddOutcomeLinks(Exam exam, IReadOnlyCollection<OutcomeShareLink> links)
    {
        var questions = exam.AnswerKey!.Questions.ToDictionary(item => item.CanonicalQuestionNumber);
        dbContext.QuestionLearningOutcomes.AddRange(links.Select(link => new QuestionLearningOutcome
        {
            Id = Guid.NewGuid(),
            ExamId = exam.Id,
            ExamQuestionId = questions[link.QuestionNumber].Id,
            LearningOutcomeId = link.LearningOutcomeId,
            SharePercent = link.SharePercent
        }));
    }

    private static List<LearningOutcomeQuestionMapResponse> BuildOutcomeResponses(Exam exam, IReadOnlyCollection<QuestionLearningOutcome> links)
    {
        if (exam.AnswerKey is null) return [];
        var numbers = exam.AnswerKey.Questions.ToDictionary(item => item.Id, item => item.CanonicalQuestionNumber);
        return links
            .GroupBy(item => item.LearningOutcomeId)
            .Select(group =>
            {
                var shares = group
                    .Select(item => new QuestionShareResponse(numbers[item.ExamQuestionId], item.SharePercent))
                    .OrderBy(item => item.QuestionNumber)
                    .ToList();
                return new LearningOutcomeQuestionMapResponse(group.Key, shares.Select(item => item.QuestionNumber).ToList(), shares);
            })
            .ToList();
    }

    private async Task EnsureQuestionScoresCompleteAsync(Exam exam, CancellationToken cancellationToken)
    {
        var questions = exam.AnswerKey?.Questions;
        if (questions is null || questions.Count == 0 || questions.Any(item => item.Points <= 0)) return;
        var missingCount = await dbContext.ExamImports
            .Where(item => item.ExamId == exam.Id)
            .SelectMany(item => item.ImportedStudents)
            .CountAsync(student => !dbContext.ExamResults.Any(result => result.ImportedStudentId == student.Id && (result.Status == GradeStatus.Graded || result.Status == GradeStatus.Absent)), cancellationToken);
        if (missingCount > 0) throw new InvalidOperationException($"{missingCount} öğrencinin soru puanları eksik. Puanları tamamlayın ya da öğrenciyi sınava girmedi olarak işaretleyin.");
    }

    private async Task ValidatePreviousStepsAsync(Exam exam, CancellationToken cancellationToken)
    {
        if (exam.EvaluationType == EvaluationType.OpenEnded)
        {
            await EnsureQuestionScoresCompleteAsync(exam, cancellationToken);
            return;
        }
        if (!await dbContext.ExamImports.AnyAsync(item => item.ExamId == exam.Id, cancellationToken)) throw new InvalidOperationException("Sınavı tamamlamak için dosya yükleme adımını tamamlamalısınız.");
        if (exam.AnswerKey is null || exam.AnswerKey.Status != AnswerKeyStatus.Validated) throw new InvalidOperationException("Sınavı tamamlamak için cevap anahtarını doğrulamalısınız.");
        if (!exam.MatchingConfirmed) throw new InvalidOperationException("Sınavı tamamlamak için veri eşleştirmesini onaylamalısınız.");
        if (exam.EvaluationType == EvaluationType.Mixed) await MixedExamState.EnsureReadyToCompleteAsync(dbContext, exam, cancellationToken);
        var results = await dbContext.ExamResults.AsNoTracking().Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        if (results.Count == 0 || results.Any(item => item.Status is GradeStatus.NotEntered or GradeStatus.Incomplete)) throw new InvalidOperationException("Sınavı tamamlamak için not hesaplamasını tamamlamalısınız.");
        if (results.Any(item => ResultFreshness.IsOutdated(item, exam, exam.AnswerKey))) throw new InvalidOperationException(ResultFreshness.StaleMessage);
    }
}
