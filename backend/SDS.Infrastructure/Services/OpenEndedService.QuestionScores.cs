// Açık uçlu ve karma sınavda soru bazlı puan okuma, kaydetme ve XLSX şablonu işlemlerini yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

public sealed partial class OpenEndedService
{
    private const string NoQuestionPointsMessage = "Bu sınavda soru puanları tanımlı değil; önce sınav ayarlarında soru başına azami puanı girin.";
    private const string CompletedQuestionMessage = "Tamamlanmış sınavda yalnız notlandırılmış ya da sınava girmedi işaretlenmiş öğrencinin soru puanları gerekçeli olarak girilebilir.";

    public async Task<QuestionScoreSheetResponse?> GetQuestionScoresAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, false, cancellationToken);
        if (exam is null) return null;
        EnsureHasOpenSection(exam);
        var key = await LoadScoredKeyAsync(exam, cancellationToken);
        return await BuildSheetAsync(exam, key, cancellationToken);
    }

    public async Task<byte[]?> GetQuestionScoreTemplateAsync(Guid examId, CancellationToken cancellationToken)
    {
        var sheet = await GetQuestionScoresAsync(examId, cancellationToken);
        if (sheet is null) return null;
        var rows = sheet.Students.Select(student => new QuestionScoreTemplateRow(student.StudentNumber, student.Scores.Select(item => item.Points).ToList())).ToList();
        return QuestionScoreWorkbook.CreateTemplate(sheet.Questions.Select(item => item.QuestionNumber).ToList(), rows);
    }

    public async Task<QuestionScoreSheetResponse?> SaveQuestionScoresAsync(Guid examId, SaveQuestionScoresRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureCorrectableAsync(dbContext, exam, cancellationToken);
        EnsureHasOpenSection(exam);
        var reason = RequireReason(request.Reason);
        if (request.Students.Count == 0) throw new ArgumentException("Kaydedilecek soru puanı bulunamadı.");
        var studentIds = request.Students.Select(item => item.ImportedStudentId).ToList();
        if (studentIds.Distinct().Count() != studentIds.Count) throw new ArgumentException("Aynı öğrenci istekte birden fazla kez yer alamaz.");
        var knownCount = await dbContext.ExamImports.Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).CountAsync(item => studentIds.Contains(item.Id), cancellationToken);
        if (knownCount != studentIds.Count) throw new KeyNotFoundException("Öğrenci bulunamadı.");
        var results = await LoadResultsAsync(examId, studentIds, cancellationToken);
        var isCompleted = exam.Status == ExamStatus.Completed;
        if (isCompleted && studentIds.Any(id => !results.TryGetValue(id, out var found) || found.Status is not (GradeStatus.Graded or GradeStatus.Absent))) throw new InvalidOperationException(CompletedQuestionMessage);
        var key = await LoadScoredKeyAsync(exam, cancellationToken);
        var questions = MixedExamState.ManualQuestions(key).ToDictionary(item => item.CanonicalQuestionNumber);
        var changes = request.Students.ToDictionary(item => item.ImportedStudentId, item => ValidateScores(item.Scores, questions));
        var scores = await LoadScoresAsync(examId, studentIds, cancellationToken);
        if (isCompleted && !request.ConfirmOverrideReplacement)
        {
            var overriddenCount = changes.Count(change => ReplacesHandGivenScore(new StudentScoreWrite(exam, key, change.Key, results[change.Key], scores[change.Key].ToList(), change.Value)));
            if (overriddenCount > 0) throw new OverrideReplacementConfirmationRequiredException(new OverrideReplacementConfirmationResponse(overriddenCount));
        }
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        foreach (var (studentId, studentChanges) in changes)
        {
            results.TryGetValue(studentId, out var result);
            var write = new StudentScoreWrite(exam, key, studentId, result, scores[studentId].ToList(), studentChanges);
            var outcome = await ApplyScoresAsync(write, cancellationToken);
            if (outcome is null) continue;
            if (isCompleted) AddCorrection(outcome.Result!.Id, outcome.PreviousScore, outcome.Result.AdjustedScore!.Value, reason);
            var targetType = outcome.Result is null ? "ImportedStudent" : "ExamResult";
            await auditLog.WriteAsync(AuditActions.OpenEndedGradeSaved, targetType, outcome.Result?.Id ?? studentId, outcome.PreviousValue, outcome.NewValue, reason, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        await RecalculateMixedAsync(exam, key, cancellationToken);
        await RefreshTermResultsAsync(exam.CourseId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await BuildSheetAsync(exam, key, cancellationToken);
    }

    private async Task<(int ImportedCount, IReadOnlyCollection<string> Issues)> ImportQuestionScoresAsync(Exam exam, ExamAnswerKey key, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var scored = MixedExamState.ManualQuestions(key);
        var rows = QuestionScoreWorkbook.Read(content, fileName, scored.Select(item => item.CanonicalQuestionNumber).ToList());
        var students = await dbContext.ExamImports.Where(item => item.ExamId == exam.Id).SelectMany(item => item.ImportedStudents).ToDictionaryAsync(item => item.StudentNumber, StringComparer.Ordinal, cancellationToken);
        var questions = scored.ToDictionary(item => item.CanonicalQuestionNumber);
        var issues = new List<string>();
        var changes = new Dictionary<Guid, Dictionary<Guid, decimal?>>();
        var seenNumbers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!students.TryGetValue(row.StudentNumber, out var student)) { issues.Add($"{row.RowNumber}. satır: Öğrenci sınıf listesinde bulunamadı."); continue; }
            if (!seenNumbers.Add(row.StudentNumber)) { issues.Add($"{row.RowNumber}. satır: Öğrenci numarası tekrar ediyor."); continue; }
            var valid = new Dictionary<Guid, decimal?>();
            foreach (var cell in row.Cells)
            {
                var question = questions[cell.QuestionNumber];
                if (cell.IsInvalid) { issues.Add($"{row.RowNumber}. satır, S{cell.QuestionNumber}: Puan sayı olmalıdır."); continue; }
                if (cell.Points is null) continue;
                if (cell.Points < 0 || cell.Points > question.Points) { issues.Add($"{row.RowNumber}. satır, S{cell.QuestionNumber}: Puan 0 ile {question.Points:0.##} arasında olmalıdır."); continue; }
                valid[question.Id] = OpenEndedScoreCalculator.Round(cell.Points.Value);
            }
            if (valid.Count > 0) changes[student.Id] = valid;
        }
        var studentIds = changes.Keys.ToList();
        var results = await LoadResultsAsync(exam.Id, studentIds, cancellationToken);
        var scores = await LoadScoresAsync(exam.Id, studentIds, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        foreach (var (studentId, studentChanges) in changes)
        {
            results.TryGetValue(studentId, out var result);
            await ApplyScoresAsync(new StudentScoreWrite(exam, key, studentId, result, scores[studentId].ToList(), studentChanges), cancellationToken);
        }
        await auditLog.WriteAsync(AuditActions.OpenEndedGradesImported, "Exam", exam.Id, null, $"Students={changes.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await RecalculateMixedAsync(exam, key, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (changes.Count, issues);
    }

    private async Task RecalculateMixedAsync(Exam exam, ExamAnswerKey key, CancellationToken cancellationToken)
    {
        if (exam.EvaluationType != EvaluationType.Mixed || exam.Status == ExamStatus.Completed) return;
        if (!exam.MatchingConfirmed || key.Status != AnswerKeyStatus.Validated) return;
        await gradeService.CalculateAsync(exam.Id, cancellationToken);
    }

    private async Task<StudentScoreOutcome?> ApplyScoresAsync(StudentScoreWrite write, CancellationToken cancellationToken)
    {
        var questions = MixedExamState.ManualQuestions(write.Key);
        var questionIds = questions.Select(item => item.Id).ToList();
        var current = write.Existing.ToDictionary(item => item.ExamQuestionId, item => item.Points);
        var next = MergeScores(current, write.Changes);
        var total = QuestionScoring.Total(questionIds, next);
        var isCompleted = write.Exam.Status == ExamStatus.Completed;
        if (isCompleted && !total.IsComplete) throw new InvalidOperationException("Tamamlanmış sınavda öğrencinin tüm soru puanları dolu olmalıdır.");
        var changedIds = ChangedQuestionIds(questionIds, current, next);
        if (changedIds.Count == 0) return null;

        var result = write.Result;
        var isMixed = write.Exam.EvaluationType == EvaluationType.Mixed;
        if (result is null && !isMixed)
        {
            result = new ExamResult { Id = Guid.NewGuid(), ExamId = write.Exam.Id, ImportedStudentId = write.StudentId, Status = GradeStatus.NotEntered };
            dbContext.ExamResults.Add(result);
        }
        var previousScore = result?.AdjustedScore ?? 0;
        var previousValue = DescribeScores(questions, result, current, changedIds);
        StoreScores(write, next, changedIds);
        if (isMixed && !isCompleted) return new StudentScoreOutcome(result, previousScore, previousValue, DescribeScores(questions, null, next, changedIds));

        var scored = result!;
        if (isMixed)
        {
            var restored = isCompleted && scored.Status == GradeStatus.Absent
                ? await RestoreOpticalScoreAsync(write.Exam, write.StudentId, cancellationToken)
                : null;
            var mixedRawScore = restored is null ? MixedRawScore(scored, total.Sum) : OpenEndedScoreCalculator.Round(restored.Value + total.Sum);
            scored.ManualScore = total.Sum;
            OpenEndedResultScoring.ApplyRawScore(scored, mixedRawScore, write.Key.MaximumScore);
        }
        else if (total.IsComplete)
        {
            OpenEndedResultScoring.ApplyRawScore(scored, total.Sum, write.Key.MaximumScore);
        }
        else
        {
            scored.RawScore = null;
            scored.ScaledScore = null;
            scored.AdjustedScore = null;
            scored.Status = total.EnteredCount > 0 ? GradeStatus.Incomplete : GradeStatus.NotEntered;
        }
        scored.CalculatedAt = DateTime.UtcNow;
        scored.UpdatedAt = DateTime.UtcNow;
        await ResultFinalizer.SyncAsync(scored, policies, cancellationToken);
        return new StudentScoreOutcome(scored, previousScore, previousValue, DescribeScores(questions, scored, next, changedIds));
    }

    private static bool ReplacesHandGivenScore(StudentScoreWrite write)
    {
        var result = write.Result!;
        var maximumScore = write.Key.MaximumScore;
        if (!OpenEndedResultScoring.HasHandGivenScore(result, maximumScore)) return false;
        var questionIds = MixedExamState.ManualQuestions(write.Key).Select(item => item.Id).ToList();
        var current = write.Existing.ToDictionary(item => item.ExamQuestionId, item => item.Points);
        var next = MergeScores(current, write.Changes);
        var total = QuestionScoring.Total(questionIds, next);
        if (!total.IsComplete || ChangedQuestionIds(questionIds, current, next).Count == 0) return false;
        var rawScore = write.Exam.EvaluationType == EvaluationType.Mixed ? MixedRawScore(result, total.Sum) : total.Sum;
        if (OpenEndedResultScoring.HasSameRawScore(result, rawScore, maximumScore)) return false;
        return OpenEndedResultScoring.AdjustedFor(result, rawScore, maximumScore) != result.AdjustedScore;
    }

    private static Dictionary<Guid, decimal> MergeScores(IReadOnlyDictionary<Guid, decimal> current, IReadOnlyDictionary<Guid, decimal?> changes)
    {
        var next = new Dictionary<Guid, decimal>(current);
        foreach (var (questionId, points) in changes)
        {
            if (points.HasValue) next[questionId] = points.Value;
            else next.Remove(questionId);
        }
        return next;
    }

    private static List<Guid> ChangedQuestionIds(IEnumerable<Guid> questionIds, IReadOnlyDictionary<Guid, decimal> current, IReadOnlyDictionary<Guid, decimal> next)
    {
        return questionIds
            .Where(id => current.ContainsKey(id) != next.ContainsKey(id) || current.GetValueOrDefault(id) != next.GetValueOrDefault(id))
            .ToList();
    }

    private static decimal MixedRawScore(ExamResult result, decimal manualTotal)
    {
        var opticalScore = result.Status == GradeStatus.Graded ? (result.RawScore ?? 0) - result.ManualScore : 0;
        return OpenEndedScoreCalculator.Round(opticalScore + manualTotal);
    }

    private void StoreScores(StudentScoreWrite write, IReadOnlyDictionary<Guid, decimal> next, IReadOnlyCollection<Guid> changedIds)
    {
        foreach (var questionId in changedIds)
        {
            var entity = write.Existing.SingleOrDefault(item => item.ExamQuestionId == questionId);
            if (!next.TryGetValue(questionId, out var points))
            {
                if (entity is not null) dbContext.StudentQuestionScores.Remove(entity);
                continue;
            }
            if (entity is null)
            {
                dbContext.StudentQuestionScores.Add(new StudentQuestionScore { Id = Guid.NewGuid(), ExamId = write.Exam.Id, ImportedStudentId = write.StudentId, ExamQuestionId = questionId, Points = points, UpdatedAt = DateTime.UtcNow });
                continue;
            }
            entity.Points = points;
            entity.UpdatedAt = DateTime.UtcNow;
        }
    }

    private static string DescribeScores(IReadOnlyCollection<ExamQuestion> questions, ExamResult? result, IReadOnlyDictionary<Guid, decimal> scores, IReadOnlyCollection<Guid> changedIds)
    {
        var total = result is null
            ? $"Manual={FormatScore(scores.Values.Sum())}"
            : result.Status == GradeStatus.Graded && result.AdjustedScore.HasValue ? FormatScore(result.AdjustedScore.Value) : result.Status.ToString();
        var details = questions
            .Where(item => changedIds.Contains(item.Id))
            .Select(item => $"S{item.CanonicalQuestionNumber}={(scores.TryGetValue(item.Id, out var points) ? FormatScore(points) : "-")}");
        return $"{total} ({string.Join("; ", details)})";
    }

    private static Dictionary<Guid, decimal?> ValidateScores(IReadOnlyCollection<QuestionScoreInput> inputs, IReadOnlyDictionary<int, ExamQuestion> questions)
    {
        var changes = new Dictionary<Guid, decimal?>();
        foreach (var input in inputs)
        {
            if (!questions.TryGetValue(input.QuestionNumber, out var question)) throw new ArgumentException($"{input.QuestionNumber} numaralı soru bu sınavda bulunmuyor.");
            if (changes.ContainsKey(question.Id)) throw new ArgumentException($"S{input.QuestionNumber} istekte birden fazla kez yer alıyor.");
            if (input.Points < 0 || input.Points > question.Points) throw new ArgumentException($"S{input.QuestionNumber} puanı 0 ile {question.Points:0.##} arasında olmalıdır.");
            changes[question.Id] = input.Points.HasValue ? OpenEndedScoreCalculator.Round(input.Points.Value) : null;
        }
        return changes;
    }

    private async Task<ExamAnswerKey> LoadScoredKeyAsync(Exam exam, CancellationToken cancellationToken)
    {
        var key = await LoadKeyAsync(exam.Id, cancellationToken);
        if (exam.EvaluationType == EvaluationType.Mixed)
        {
            return MixedExamState.ManualQuestions(key).Count > 0 ? key : throw new InvalidOperationException("Önce cevap anahtarında açık uçlu soruları ve azami puanlarını tanımlayın.");
        }
        return HasQuestionPoints(key) ? key : throw new InvalidOperationException(NoQuestionPointsMessage);
    }

    private async Task<ExamAnswerKey> LoadKeyAsync(Guid examId, CancellationToken cancellationToken)
    {
        return await dbContext.ExamAnswerKeys.AsNoTracking().Include(item => item.Questions).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken)
            ?? throw new InvalidOperationException("Önce açık uçlu sınav ayarlarını kaydedin.");
    }

    private static bool HasQuestionPoints(ExamAnswerKey key) => key.Questions.Count > 0 && key.Questions.All(item => item.Points > 0);

    private Task<Dictionary<Guid, ExamResult>> LoadResultsAsync(Guid examId, IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken)
    {
        return dbContext.ExamResults.Include(item => item.Adjustments)
            .Where(item => item.ExamId == examId && studentIds.Contains(item.ImportedStudentId))
            .ToDictionaryAsync(item => item.ImportedStudentId, cancellationToken);
    }

    private async Task<ILookup<Guid, StudentQuestionScore>> LoadScoresAsync(Guid examId, IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken)
    {
        var scores = await dbContext.StudentQuestionScores.Where(item => item.ExamId == examId && studentIds.Contains(item.ImportedStudentId)).ToListAsync(cancellationToken);
        return scores.ToLookup(item => item.ImportedStudentId);
    }

    private async Task<QuestionScoreSheetResponse> BuildSheetAsync(Exam exam, ExamAnswerKey key, CancellationToken cancellationToken)
    {
        var questions = MixedExamState.ManualQuestions(key);
        var students = await dbContext.ExamImports.Where(item => item.ExamId == exam.Id).SelectMany(item => item.ImportedStudents).AsNoTracking().ToListAsync(cancellationToken);
        var results = await dbContext.ExamResults.AsNoTracking().Where(item => item.ExamId == exam.Id).ToDictionaryAsync(item => item.ImportedStudentId, cancellationToken);
        var scores = (await dbContext.StudentQuestionScores.AsNoTracking().Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken)).ToLookup(item => item.ImportedStudentId);
        var isMixed = exam.EvaluationType == EvaluationType.Mixed;
        var matches = isMixed
            ? await dbContext.StudentMatches.AsNoTracking().Where(item => item.ExamId == exam.Id && item.ImportedStudentId != null).ToDictionaryAsync(item => item.ImportedStudentId!.Value, cancellationToken)
            : [];
        var restorable = isMixed && exam.Status == ExamStatus.Completed
            ? await FindRestorableRecordsAsync(exam.Id, students, cancellationToken)
            : [];
        var rows = students.OrderBy(item => item.StudentNumber, StringComparer.Ordinal).Select(student =>
        {
            results.TryGetValue(student.Id, out var result);
            matches.TryGetValue(student.Id, out var match);
            var values = scores[student.Id].ToDictionary(item => item.ExamQuestionId, item => item.Points);
            var cells = questions.Select(question => new StudentQuestionScoreResponse(question.CanonicalQuestionNumber, values.TryGetValue(question.Id, out var points) ? points : null)).ToList();
            bool? hasOpticalRecord = match is null ? null : match.OpticalExamRecordId.HasValue;
            var hasConflict = exam.Status != ExamStatus.Completed && hasOpticalRecord == false && values.Count > 0;
            var opticalScore = isMixed && result?.Status == GradeStatus.Graded ? result.RawScore - result.ManualScore : null;
            return new StudentScoreRowResponse(student.Id, student.StudentNumber, $"{student.FirstName} {student.LastName}".Trim(), result?.Status ?? GradeStatus.NotEntered, cells, values.Values.Sum(), result?.RawScore, result?.ReportedScore, values.Count == questions.Count, hasOpticalRecord, hasConflict, opticalScore, result?.Status == GradeStatus.Absent && restorable.ContainsKey(student.Id));
        }).ToList();
        var maximums = questions.Select(item => new QuestionMaximumResponse(item.CanonicalQuestionNumber, item.Points)).ToList();
        return new QuestionScoreSheetResponse(exam.Id, key.MaximumScore, exam.Status == ExamStatus.Completed, maximums, rows, rows.Count(item => item.HasConflict));
    }

    private sealed record StudentScoreWrite(Exam Exam, ExamAnswerKey Key, Guid StudentId, ExamResult? Result, List<StudentQuestionScore> Existing, IReadOnlyDictionary<Guid, decimal?> Changes);

    private sealed record StudentScoreOutcome(ExamResult? Result, decimal PreviousScore, string PreviousValue, string NewValue);
}
