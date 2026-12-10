// Cevap anahtarını doğrular, kaydeder ve kitapçık soru eşleşmelerini yönetir.
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AnswerKeys;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class AnswerKeyService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog auditLog, ICurrentUser? currentUser = null, SDS.Application.BookletMapping.IBookletMappingSuggestionGenerator? suggestionGenerator = null) : IAnswerKeyService
{
    private static readonly JsonSerializerOptions ContentOptions = new() { Converters = { new JsonStringEnumConverter() } };

    public async Task<AnswerKeyResponse?> GetAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, false, cancellationToken);
        if (exam is null) return null;
        EnsureHasOpticalSection(exam);
        var key = await dbContext.ExamAnswerKeys.AsNoTracking().Include(item => item.Questions).Include(item => item.Booklets).ThenInclude(item => item.Questions).ThenInclude(item => item.ExamQuestion).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        return key is null ? EmptyResponse(examId) : ToResponse(exam, key, await LoadSuggestionsAsync(examId, cancellationToken));
    }

    public async Task<AnswerKeyResponse?> UpdateAsync(Guid examId, UpdateAnswerKeyRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        EnsureHasOpticalSection(exam);
        if (exam.Status == ExamStatus.Completed) throw new InvalidOperationException("Tamamlanmış sınavın cevap anahtarı değiştirilemez. Düzeltme gerekiyorsa gerekçeli not düzeltmesi kullanın.");
        var isMixed = exam.EvaluationType == EvaluationType.Mixed;
        if (!isMixed && request.ManualQuestions is { Count: > 0 }) throw new ArgumentException("Açık uçlu sorular yalnızca karma sınavlarda tanımlanabilir.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.ExamAnswerKeys.Include(item => item.Questions).Include(item => item.Booklets).ThenInclude(item => item.Questions).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var existingManual = isMixed && existing is not null ? MixedExamState.ManualQuestions(existing) : [];
        var existingPoints = existingManual.Select(item => item.Points).ToList();
        var manualPoints = !isMixed ? [] : request.ManualQuestions?.Select(item => item.Points).ToList() ?? existingPoints;
        var validationIssues = Validate(request, isMixed, manualPoints);
        if (validationIssues.Count > 0) throw new ArgumentException(string.Join(" ", validationIssues));
        var scores = isMixed ? await dbContext.StudentQuestionScores.Where(item => item.ExamId == examId).ToListAsync(cancellationToken) : [];
        var resetsScores = scores.Count > 0 && !existingPoints.SequenceEqual(manualPoints);
        if (resetsScores && !request.ConfirmScoreReset) throw new ScoreResetConfirmationRequiredException(new ScoreResetConfirmationResponse(scores.Select(item => item.ImportedStudentId).Distinct().Count()));
        var ordinals = existingManual.Select((question, index) => (question.Id, index)).ToDictionary(item => item.Id, item => item.index);
        List<KeptScore> keptScores = resetsScores ? [] : scores.Select(item => new KeptScore(item.ImportedStudentId, ordinals[item.ExamQuestionId], item.Points, item.UpdatedAt)).ToList();
        var opticalCount = existing is null ? 0 : MixedExamState.OpticalQuestionCount(exam, existing);
        var snapshot = await TakeSnapshotAsync(examId, existing, opticalCount, cancellationToken);
        var previousStatus = existing?.Status.ToString();
        if (existing is not null)
        {
            var oldMappings = await dbContext.BookletQuestionMappings.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
            dbContext.BookletQuestionMappings.RemoveRange(oldMappings);
            dbContext.BookletMappingSuggestions.RemoveRange(await dbContext.BookletMappingSuggestions.Where(item => item.ExamId == examId).ToListAsync(cancellationToken));
            dbContext.StudentQuestionScores.RemoveRange(scores);
            dbContext.ExamAnswerKeys.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        var answerKey = CreateAnswerKey(examId, request, snapshot, manualPoints);
        if (isMixed && manualPoints.Count == 0) answerKey.Status = AnswerKeyStatus.Draft;
        dbContext.ExamAnswerKeys.Add(answerKey);
        var versionNo = (await dbContext.ExamAnswerKeyVersions.Where(item => item.ExamId == examId).MaxAsync(item => (int?)item.VersionNo, cancellationToken) ?? 0) + 1;
        dbContext.ExamAnswerKeyVersions.Add(new ExamAnswerKeyVersion { Id = Guid.NewGuid(), ExamId = examId, VersionNo = versionNo, Status = answerKey.Status, MaximumScore = answerKey.MaximumScore, QuestionCount = answerKey.QuestionCount, ContentJson = JsonSerializer.Serialize(request, ContentOptions), CreatedAt = DateTime.UtcNow, CreatedByUserId = currentUser?.Get().Id });
        await dbContext.SaveChangesAsync(cancellationToken);
        var restoredMappings = RestoreMappings(examId, answerKey, snapshot, request.QuestionCount);
        var droppedLinks = RestoreOutcomeLinks(examId, answerKey, snapshot, isMixed ? request.QuestionCount : answerKey.QuestionCount);
        RestoreScores(examId, answerKey, keptScores);
        if (resetsScores) await ResetResultsAsync(examId, cancellationToken);
        await SyncCancellationSuggestionsAsync(examId, answerKey, snapshot, restoredMappings, cancellationToken);
        var auditAction = answerKey.Status == AnswerKeyStatus.Validated ? AuditActions.AnswerKeyValidated : AuditActions.AnswerKeySaved;
        await auditLog.WriteAsync(auditAction, "Exam", examId, previousStatus, answerKey.Status.ToString(), null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await GenerateBookletSuggestionsAsync(examId, cancellationToken);
        return ToResponse(exam, answerKey, await LoadSuggestionsAsync(examId, cancellationToken), droppedLinks);
    }

    public async Task<IReadOnlyCollection<AnswerKeyVersionResponse>?> GetVersionsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, false, cancellationToken);
        if (exam is null) return null;
        var versions = await dbContext.ExamAnswerKeyVersions.AsNoTracking()
            .Where(item => item.ExamId == examId)
            .OrderByDescending(item => item.VersionNo)
            .Select(item => new { item.Id, item.VersionNo, item.Status, item.MaximumScore, item.QuestionCount, item.CreatedAt, item.CreatedByUserId })
            .ToListAsync(cancellationToken);
        var userIds = versions.Where(item => item.CreatedByUserId.HasValue).Select(item => item.CreatedByUserId!.Value).Distinct().ToList();
        var names = await dbContext.Users.AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.DisplayName, cancellationToken);
        var currentNo = versions.Count == 0 ? 0 : versions.Max(item => item.VersionNo);
        return versions
            .Select(item => new AnswerKeyVersionResponse(item.Id, item.VersionNo, item.Status, item.MaximumScore, item.QuestionCount, item.CreatedAt, item.CreatedByUserId, item.CreatedByUserId.HasValue && names.TryGetValue(item.CreatedByUserId.Value, out var name) ? name : string.Empty, item.VersionNo == currentNo))
            .ToList();
    }

    private async Task<KeySnapshot> TakeSnapshotAsync(Guid examId, ExamAnswerKey? existing, int opticalCount, CancellationToken cancellationToken)
    {
        var states = new Dictionary<(string Code, int Display), (ExamQuestionStatus Status, QuestionCancellationPolicy Policy)>();
        if (existing is not null)
        {
            foreach (var booklet in existing.Booklets)
                foreach (var question in booklet.Questions)
                    states[(booklet.BookletCode, question.DisplayQuestionNumber)] = (question.Status, question.CancellationPolicy);
        }
        var mappings = await dbContext.BookletQuestionMappings.AsNoTracking().Where(item => item.ExamId == examId).Select(item => new MappingSnapshot(item.ReferenceBooklet.BookletCode, item.Booklet.BookletCode, item.ReferenceQuestionNumber, item.BookletQuestionNumber, item.ChoiceMap)).ToListAsync(cancellationToken);
        var links = await dbContext.QuestionLearningOutcomes.AsNoTracking().Where(item => item.ExamId == examId).Select(item => new OutcomeLinkSnapshot(item.ExamQuestion.CanonicalQuestionNumber, item.LearningOutcomeId, item.SharePercent)).ToListAsync(cancellationToken);
        return new KeySnapshot(states, mappings, links, opticalCount);
    }

    private async Task GenerateBookletSuggestionsAsync(Guid examId, CancellationToken cancellationToken)
    {
        if (suggestionGenerator is null) return;
        try
        {
            await suggestionGenerator.GenerateAsync(examId, null, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }
    }

    private IReadOnlyCollection<BookletQuestionMapping> RestoreMappings(Guid examId, ExamAnswerKey key, KeySnapshot snapshot, int questionCount)
    {
        var referenceCode = BookletMappingResolver.ReferenceBookletCode(key.Booklets.ToList());
        var reference = key.Booklets.Single(item => item.BookletCode == referenceCode);
        var restored = new List<BookletQuestionMapping>();
        if (snapshot.OpticalCount != questionCount) return restored;
        foreach (var group in snapshot.Mappings.Where(item => item.ReferenceCode == referenceCode && item.BookletCode != referenceCode).GroupBy(item => item.BookletCode))
        {
            var booklet = key.Booklets.FirstOrDefault(item => item.BookletCode == group.Key);
            if (booklet is null || group.Count() != questionCount) continue;
            restored.AddRange(group.Select(item => new BookletQuestionMapping { Id = Guid.NewGuid(), ExamId = examId, ReferenceBookletId = reference.Id, BookletId = booklet.Id, ReferenceQuestionNumber = item.ReferenceQuestionNumber, BookletQuestionNumber = item.BookletQuestionNumber, ChoiceMap = item.ChoiceMap }));
        }
        dbContext.BookletQuestionMappings.AddRange(restored);
        return restored;
    }

    private int RestoreOutcomeLinks(Guid examId, ExamAnswerKey key, KeySnapshot snapshot, int opticalCount)
    {
        var questions = key.Questions.ToDictionary(item => item.CanonicalQuestionNumber);
        var dropped = 0;
        foreach (var link in snapshot.OutcomeLinks.Distinct())
        {
            var isManual = link.CanonicalQuestionNumber > snapshot.OpticalCount && snapshot.OpticalCount > 0;
            var number = isManual ? opticalCount + link.CanonicalQuestionNumber - snapshot.OpticalCount : link.CanonicalQuestionNumber;
            if (!isManual && number > opticalCount || !questions.TryGetValue(number, out var question))
            {
                dropped++;
                continue;
            }
            dbContext.QuestionLearningOutcomes.Add(new QuestionLearningOutcome { Id = Guid.NewGuid(), ExamId = examId, ExamQuestionId = question.Id, LearningOutcomeId = link.LearningOutcomeId, SharePercent = link.SharePercent });
        }
        return dropped;
    }

    private void RestoreScores(Guid examId, ExamAnswerKey key, IReadOnlyCollection<KeptScore> scores)
    {
        if (scores.Count == 0) return;
        var questions = MixedExamState.ManualQuestions(key);
        dbContext.StudentQuestionScores.AddRange(scores.Select(item => new StudentQuestionScore { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = item.ImportedStudentId, ExamQuestionId = questions[item.Ordinal].Id, Points = item.Points, UpdatedAt = item.UpdatedAt }));
    }

    private async Task ResetResultsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var results = await dbContext.ExamResults.Include(item => item.Adjustments).Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var neutralizedIds = await ManualOverrideState.GetNeutralizedIdsAsync(dbContext, results, cancellationToken);
        foreach (var result in results)
        {
            result.RawScore = null;
            result.ScaledScore = null;
            result.ManualScore = 0;
            if (!ManualOverrideState.HasActiveOverride(result, neutralizedIds)) result.AdjustedScore = null;
            result.Status = GradeStatus.NotEntered;
            result.UpdatedAt = DateTime.UtcNow;
        }
    }

    private async Task SyncCancellationSuggestionsAsync(Guid examId, ExamAnswerKey key, KeySnapshot snapshot, IReadOnlyCollection<BookletQuestionMapping> mappings, CancellationToken cancellationToken)
    {
        var lookup = mappings.ToLookup(item => item.BookletId);
        var suggestions = await dbContext.QuestionCancellationSuggestions.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var current = key.Booklets.SelectMany(booklet => booklet.Questions.Select(question => (Code: booklet.BookletCode, Question: question))).ToDictionary(item => (item.Code, item.Question.DisplayQuestionNumber), item => item.Question);
        foreach (var suggestion in suggestions.Where(item => item.Status != CancellationSuggestionStatus.Approved).ToList())
        {
            var sourceCancelled = current.TryGetValue((suggestion.SourceBookletCode, suggestion.SourceQuestionNumber), out var source) && source.Status == ExamQuestionStatus.Cancelled;
            var targetActive = current.TryGetValue((suggestion.TargetBookletCode, suggestion.TargetQuestionNumber), out var target) && target.Status == ExamQuestionStatus.Active;
            if (sourceCancelled && (targetActive || suggestion.Status == CancellationSuggestionStatus.Rejected)) continue;
            dbContext.QuestionCancellationSuggestions.Remove(suggestion);
            suggestions.Remove(suggestion);
        }
        foreach (var booklet in key.Booklets)
        {
            foreach (var question in booklet.Questions.Where(item => item.Status == ExamQuestionStatus.Cancelled))
            {
                var wasCancelled = snapshot.States.TryGetValue((booklet.BookletCode, question.DisplayQuestionNumber), out var old) && old.Status == ExamQuestionStatus.Cancelled;
                if (wasCancelled) continue;
                var referenceNumber = BookletMappingResolver.ReferenceNumber(booklet, question, lookup);
                foreach (var other in key.Booklets.Where(item => item.Id != booklet.Id))
                {
                    var counterpart = other.Questions.FirstOrDefault(item => item.Status == ExamQuestionStatus.Active && BookletMappingResolver.ReferenceNumber(other, item, lookup) == referenceNumber);
                    if (counterpart is null) continue;
                    var exists = suggestions.Any(item => item.SourceBookletCode == booklet.BookletCode && item.SourceQuestionNumber == question.DisplayQuestionNumber && item.TargetBookletCode == other.BookletCode && item.TargetQuestionNumber == counterpart.DisplayQuestionNumber);
                    if (exists) continue;
                    var suggestion = new QuestionCancellationSuggestion { Id = Guid.NewGuid(), ExamId = examId, SourceBookletCode = booklet.BookletCode, SourceQuestionNumber = question.DisplayQuestionNumber, TargetBookletCode = other.BookletCode, TargetQuestionNumber = counterpart.DisplayQuestionNumber, Policy = question.CancellationPolicy, Status = CancellationSuggestionStatus.Pending, CreatedAt = DateTime.UtcNow };
                    dbContext.QuestionCancellationSuggestions.Add(suggestion);
                    suggestions.Add(suggestion);
                }
            }
        }
    }

    private async Task<IReadOnlyCollection<QuestionCancellationSuggestion>> LoadSuggestionsAsync(Guid examId, CancellationToken cancellationToken)
    {
        return await dbContext.QuestionCancellationSuggestions.AsNoTracking().Where(item => item.ExamId == examId).OrderBy(item => item.TargetBookletCode).ThenBy(item => item.TargetQuestionNumber).ToListAsync(cancellationToken);
    }

    private async Task<Exam?> GetAccessibleExamAsync(Guid examId, bool edit, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        var allowed = edit
            ? await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)
            : await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken);
        return allowed ? exam : null;
    }

    private static void EnsureHasOpticalSection(Exam exam)
    {
        if (exam.EvaluationType == EvaluationType.OpenEnded) throw new InvalidOperationException("Cevap anahtarı yalnızca çoktan seçmeli ve karma sınavlarda kullanılabilir.");
    }

    private static List<string> Validate(UpdateAnswerKeyRequest request, bool isMixed, IReadOnlyList<decimal> manualPoints)
    {
        var issues = new List<string>();
        if (request.MaximumScore <= 0) issues.Add("Maksimum puan pozitif olmalıdır.");
        if (request.QuestionCount <= 0) issues.Add("Soru sayısı pozitif olmalıdır.");
        var opticalMaximum = request.MaximumScore - manualPoints.Sum();
        if (isMixed)
        {
            if (request.Questions.Any(item => item.Source != QuestionScoreSource.Optical)) issues.Add("Karma sınavda açık uçlu sorular ayrı bölümde tanımlanmalıdır.");
            if (manualPoints.Any(item => item <= 0)) issues.Add("Her açık uçlu sorunun azami puanı sıfırdan büyük olmalıdır.");
            if (manualPoints.Any(item => decimal.Round(item, 2) != item)) issues.Add("Açık uçlu soru puanları en fazla iki ondalık basamak içerebilir.");
            if (request.MaximumScore > 0 && opticalMaximum <= 0) issues.Add($"Açık uçlu soruların toplamı ({manualPoints.Sum():0.##}) maksimum puandan ({request.MaximumScore:0.##}) küçük olmalıdır.");
        }
        if (request.Questions.Count > request.QuestionCount) issues.Add("Soru kayıtları tanımlanan soru sayısını aşamaz.");
        if (request.Booklets.Count == 0) issues.Add("En az bir kitapçık tanımlanmalıdır.");
        if (request.Booklets.Select(item => item.BookletCode.Trim().ToUpperInvariant()).Where(item => item.Length > 0).Distinct().Count() != request.Booklets.Count) issues.Add("Kitapçık kodları tekrar edemez ve boş olamaz.");
        if (HasManualPoints(request) && request.MaximumScore > 0 && request.Questions.Sum(item => item.Points) != opticalMaximum) issues.Add(isMixed ? $"Optik ve açık uçlu soru puanlarının toplamı ({request.Questions.Sum(item => item.Points) + manualPoints.Sum():0.##}) maksimum puana ({request.MaximumScore:0.##}) eşit olmalıdır." : $"Soru puanlarının toplamı ({request.Questions.Sum(item => item.Points)}) maksimum puana ({request.MaximumScore}) eşit olmalıdır.");
        var questions = request.Questions.GroupBy(item => item.CanonicalQuestionNumber).ToList();
        if (questions.Any(item => item.Key <= 0 || item.Key > request.QuestionCount || item.Count() > 1)) issues.Add("Mantıksal soru numaraları geçersiz veya tekrarlı.");
        if (request.Questions.Any(item => item.Status == ExamQuestionStatus.Active && item.CanonicalQuestionNumber <= 0)) issues.Add("Aktif soru numarası geçersiz.");
        foreach (var booklet in request.Booklets)
        {
            var displayNumbers = booklet.Questions.GroupBy(item => item.DisplayQuestionNumber).ToList();
            var logicalNumbers = booklet.Questions.GroupBy(item => item.ExamQuestionNumber).ToList();
            if (displayNumbers.Any(item => item.Key <= 0 || item.Count() > 1)) issues.Add($"{booklet.BookletCode} kitapçığında görüntülenen soru numaraları tekrar edemez.");
            if (logicalNumbers.Any(item => item.Key <= 0 || item.Count() > 1)) issues.Add($"{booklet.BookletCode} kitapçığında aynı mantıksal soru tekrar edemez.");
            foreach (var question in booklet.Questions)
            {
                var accepted = question.AcceptedAnswers.Select(item => item.Trim().ToUpperInvariant()).Where(item => item.Length > 0).ToList();
                if (accepted.Any(item => item is not ("A" or "B" or "C" or "D" or "E")) || accepted.Count != accepted.Distinct().Count()) issues.Add($"{booklet.BookletCode} kitapçığında geçersiz veya tekrarlı cevap şıkkı bulunuyor.");
                if (accepted.Count > 1 && !request.AllowMultipleAnswers) issues.Add("Birden fazla doğru şık seçimi etkin değil.");
                var logicalQuestion = request.Questions.SingleOrDefault(item => item.CanonicalQuestionNumber == question.ExamQuestionNumber);
                if (logicalQuestion is null) issues.Add($"{booklet.BookletCode} kitapçığındaki {question.ExamQuestionNumber}. mantıksal soru tanımlı değil.");
                if (logicalQuestion?.Status == ExamQuestionStatus.Active && accepted.Count == 0) continue;
            }
        }
        return issues;
    }

    private static bool HasManualPoints(UpdateAnswerKeyRequest request) => !request.DynamicScoring && request.Questions.Any(item => item.Points > 0);

    private static ExamAnswerKey CreateAnswerKey(Guid examId, UpdateAnswerKeyRequest request, KeySnapshot snapshot, IReadOnlyList<decimal> openQuestionPoints)
    {
        var points = AnswerKeyPointCalculator.Calculate(request.MaximumScore - openQuestionPoints.Sum(), request.QuestionCount);
        var manualPoints = !HasManualPoints(request) ? null : request.Questions.ToDictionary(item => item.CanonicalQuestionNumber, item => item.Points);
        var key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = examId, MaximumScore = request.MaximumScore, QuestionCount = request.QuestionCount, DynamicScoring = request.DynamicScoring, AllowMultipleAnswers = request.AllowMultipleAnswers, CancelledQuestionPolicy = request.CancelledQuestionPolicy, UpdatedAt = DateTime.UtcNow };
        key.Questions = request.Questions.Select(item => new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = item.CanonicalQuestionNumber, Points = manualPoints?[item.CanonicalQuestionNumber] ?? points[item.CanonicalQuestionNumber - 1], Status = item.Status, Source = item.Source }).ToList();
        var questionMap = key.Questions.ToDictionary(item => item.CanonicalQuestionNumber);
        var canonicalRequests = request.Questions.ToDictionary(item => item.CanonicalQuestionNumber);
        var isComplete = request.Questions.Count == request.QuestionCount && request.Booklets.Count > 0;
        key.Booklets = request.Booklets.Select(booklet =>
        {
            var code = booklet.BookletCode.Trim().ToUpperInvariant();
            var entity = new ExamBooklet { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, BookletCode = code, QuestionCount = booklet.Questions.Count };
            entity.Questions = booklet.Questions.Select(item =>
            {
                snapshot.States.TryGetValue((code, item.DisplayQuestionNumber), out var old);
                var status = ResolveStatus(item, canonicalRequests[item.ExamQuestionNumber], snapshot.States.ContainsKey((code, item.DisplayQuestionNumber)) ? old.Status : null);
                var policy = item.CancellationPolicy ?? (snapshot.States.ContainsKey((code, item.DisplayQuestionNumber)) ? old.Policy : QuestionCancellationPolicy.AwardFullPoints);
                var displayIndex = Math.Clamp(item.DisplayQuestionNumber, 1, request.QuestionCount) - 1;
                var accepted = string.Join(',', item.AcceptedAnswers.Select(answer => answer.Trim().ToUpperInvariant()).Distinct());
                return new BookletQuestion { Id = Guid.NewGuid(), ExamBookletId = entity.Id, ExamQuestionId = questionMap[item.ExamQuestionNumber].Id, DisplayQuestionNumber = item.DisplayQuestionNumber, AcceptedAnswers = accepted, Points = manualPoints?[item.ExamQuestionNumber] ?? points[displayIndex], Status = status, CancellationPolicy = policy };
            }).ToList();
            return entity;
        }).ToList();
        foreach (var question in key.Questions)
        {
            var linked = key.Booklets.SelectMany(booklet => booklet.Questions).Where(item => item.ExamQuestionId == question.Id).ToList();
            question.Status = canonicalRequests[question.CanonicalQuestionNumber].Status == ExamQuestionStatus.Cancelled || linked.Count > 0 && linked.All(item => item.Status == ExamQuestionStatus.Cancelled) ? ExamQuestionStatus.Cancelled : ExamQuestionStatus.Active;
        }
        var allAnswered = key.Booklets.All(booklet => booklet.Questions.Count == request.QuestionCount && booklet.Questions.All(item => item.Status == ExamQuestionStatus.Cancelled || item.AcceptedAnswers.Length > 0));
        key.Status = isComplete && allAnswered ? AnswerKeyStatus.Validated : AnswerKeyStatus.Draft;
        foreach (var (maximum, index) in openQuestionPoints.Select((maximum, index) => (maximum, index)))
        {
            key.Questions.Add(new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = request.QuestionCount + index + 1, Points = maximum, Status = ExamQuestionStatus.Active, Source = QuestionScoreSource.Manual });
        }
        key.QuestionCount += openQuestionPoints.Count;
        return key;
    }

    private static ExamQuestionStatus ResolveStatus(BookletQuestionRequest item, AnswerKeyQuestionRequest canonical, ExamQuestionStatus? oldStatus)
    {
        if (item.Status.HasValue) return item.Status.Value;
        if (canonical.Status == ExamQuestionStatus.Cancelled) return ExamQuestionStatus.Cancelled;
        return oldStatus ?? ExamQuestionStatus.Active;
    }

    private static AnswerKeyResponse EmptyResponse(Guid examId) => new(Guid.Empty, examId, 100, 0, true, false, CancelledQuestionPolicy.ExcludeFromTotal, AnswerKeyStatus.Draft, DateTime.UtcNow, false, [], [], ["Cevap anahtarı henüz oluşturulmadı."], [], 0);

    private static AnswerKeyResponse ToResponse(Exam exam, ExamAnswerKey key, IReadOnlyCollection<QuestionCancellationSuggestion> suggestions, int droppedOutcomeLinkCount = 0)
    {
        var isMixed = exam.EvaluationType == EvaluationType.Mixed;
        var openQuestions = isMixed ? MixedExamState.ManualQuestions(key) : [];
        var bookletQuestions = key.Booklets.SelectMany(item => item.Questions).ToList();
        var questions = key.Questions.Where(item => !isMixed || item.Source == QuestionScoreSource.Optical).OrderBy(item => item.CanonicalQuestionNumber).Select(item =>
        {
            var linked = bookletQuestions.Where(question => question.ExamQuestionId == item.Id).ToList();
            var status = item.Status == ExamQuestionStatus.Cancelled || linked.Count > 0 && linked.All(question => question.Status == ExamQuestionStatus.Cancelled) ? ExamQuestionStatus.Cancelled : ExamQuestionStatus.Active;
            return new AnswerKeyQuestionResponse(item.Id, item.CanonicalQuestionNumber, item.Points, status, item.Source);
        }).ToList();
        var booklets = key.Booklets.OrderBy(item => item.BookletCode).Select(item => new AnswerKeyBookletResponse(
            item.Id,
            item.BookletCode,
            item.QuestionCount,
            item.Questions.OrderBy(question => question.DisplayQuestionNumber).Select(question => new BookletQuestionResponse(
                question.Id,
                question.ExamQuestionId,
                question.ExamQuestion.CanonicalQuestionNumber,
                question.DisplayQuestionNumber,
                question.AcceptedAnswers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                question.Points ?? question.ExamQuestion.Points,
                question.Status,
                question.CancellationPolicy)).ToList())).ToList();
        var suggestionResponses = suggestions.Select(item => new CancellationSuggestionResponse(item.Id, item.SourceBookletCode, item.SourceQuestionNumber, item.TargetBookletCode, item.TargetQuestionNumber, item.Policy, item.Status, item.CreatedAt, item.DecidedAt)).ToList();
        var manualResponses = openQuestions.Select(item => new ManualQuestionResponse(item.CanonicalQuestionNumber, item.Points)).ToList();
        return new AnswerKeyResponse(key.Id, key.ExamId, key.MaximumScore, MixedExamState.OpticalQuestionCount(exam, key), key.DynamicScoring, key.AllowMultipleAnswers, key.CancelledQuestionPolicy, key.Status, key.UpdatedAt, key.Status == AnswerKeyStatus.Validated, questions, booklets, [], suggestionResponses, suggestions.Count(item => item.Status == CancellationSuggestionStatus.Pending), droppedOutcomeLinkCount, manualResponses);
    }

    private sealed record MappingSnapshot(string ReferenceCode, string BookletCode, int ReferenceQuestionNumber, int BookletQuestionNumber, string? ChoiceMap);
    private sealed record OutcomeLinkSnapshot(int CanonicalQuestionNumber, Guid LearningOutcomeId, decimal SharePercent);
    private sealed record KeySnapshot(Dictionary<(string Code, int Display), (ExamQuestionStatus Status, QuestionCancellationPolicy Policy)> States, IReadOnlyCollection<MappingSnapshot> Mappings, IReadOnlyCollection<OutcomeLinkSnapshot> OutcomeLinks, int OpticalCount);
    private sealed record KeptScore(Guid ImportedStudentId, int Ordinal, decimal Points, DateTime UpdatedAt);
}
