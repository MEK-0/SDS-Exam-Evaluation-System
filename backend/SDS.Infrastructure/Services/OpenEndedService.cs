// Açık uçlu sınav ayarlarını ve öğrenci ham notlarını yönetir.
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed partial class OpenEndedService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IGradeService gradeService, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : IOpenEndedService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<OpenEndedSettingsResponse?> GetSettingsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, false, cancellationToken);
        if (exam is null) return null;
        EnsureOpenEnded(exam);
        var key = await dbContext.ExamAnswerKeys.AsNoTracking().Include(item => item.Questions).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        return key is null ? null : ToSettingsResponse(key);
    }

    public async Task<OpenEndedSettingsResponse?> SaveSettingsAsync(Guid examId, SaveOpenEndedSettingsRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        EnsureOpenEnded(exam);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın ayarları değiştirilemez.");
        if (request.QuestionCount <= 0 || request.MaximumScore <= 0) throw new ArgumentException("Soru sayısı ve maksimum puan pozitif olmalıdır.");
        var requested = ResolveQuestionPoints(request);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var key = await dbContext.ExamAnswerKeys.Include(item => item.Questions).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        if (key is not null && IsSameSettings(key, request, requested)) return ToSettingsResponse(key);
        var results = await dbContext.ExamResults.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var scores = await dbContext.StudentQuestionScores.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var enteredCount = results.Where(item => item.Status != GradeStatus.NotEntered).Select(item => item.ImportedStudentId).Concat(scores.Select(item => item.ImportedStudentId)).Distinct().Count();
        if (key is not null && enteredCount > 0 && !request.ConfirmScoreReset) throw new ScoreResetConfirmationRequiredException(new ScoreResetConfirmationResponse(enteredCount));
        dbContext.StudentQuestionScores.RemoveRange(scores);
        dbContext.ExamResults.RemoveRange(results);
        if (key is null)
        {
            key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = examId };
            dbContext.ExamAnswerKeys.Add(key);
        }
        key.MaximumScore = request.MaximumScore;
        key.QuestionCount = request.QuestionCount;
        key.DynamicScoring = false;
        key.AllowMultipleAnswers = false;
        key.Status = AnswerKeyStatus.Validated;
        key.UpdatedAt = DateTime.UtcNow;
        ApplyQuestions(key, request.QuestionCount, requested);
        var auditValue = $"Questions={request.QuestionCount};Max={FormatScore(request.MaximumScore)}";
        if (requested is not null) auditValue += $";Points={string.Join('/', requested.Select(FormatScore))}";
        if (enteredCount > 0) auditValue += $";ClearedStudents={enteredCount}";
        await auditLog.WriteAsync(AuditActions.OpenEndedSettingsSaved, "Exam", examId, null, auditValue, null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSettingsResponse(key);
    }

    private static IReadOnlyList<decimal>? ResolveQuestionPoints(SaveOpenEndedSettingsRequest request)
    {
        if (request.DistributeEqually) return QuestionScoring.DistributeEqually(request.MaximumScore, request.QuestionCount);
        if (request.QuestionPoints is null) return null;
        QuestionScoring.EnsureValidMaximums(request.QuestionPoints, request.MaximumScore, request.QuestionCount);
        return request.QuestionPoints;
    }

    private static bool IsSameSettings(ExamAnswerKey key, SaveOpenEndedSettingsRequest request, IReadOnlyList<decimal>? requested)
    {
        if (key.QuestionCount != request.QuestionCount || key.MaximumScore != request.MaximumScore) return false;
        return requested is null || key.Questions.OrderBy(item => item.CanonicalQuestionNumber).Select(item => item.Points).SequenceEqual(requested);
    }

    private void ApplyQuestions(ExamAnswerKey key, int questionCount, IReadOnlyList<decimal>? points)
    {
        var surplus = key.Questions.Where(item => item.CanonicalQuestionNumber > questionCount).ToList();
        foreach (var question in surplus)
        {
            key.Questions.Remove(question);
            dbContext.ExamQuestions.Remove(question);
        }
        var existing = key.Questions.ToDictionary(item => item.CanonicalQuestionNumber);
        for (var number = 1; number <= questionCount; number++)
        {
            if (!existing.TryGetValue(number, out var question))
            {
                question = new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = number, Status = ExamQuestionStatus.Active };
                dbContext.ExamQuestions.Add(question);
            }
            question.Points = points?[number - 1] ?? 0;
            question.Source = points is null ? QuestionScoreSource.Optical : QuestionScoreSource.Manual;
        }
    }

    private static OpenEndedSettingsResponse ToSettingsResponse(ExamAnswerKey key)
    {
        var points = HasQuestionPoints(key) ? key.Questions.OrderBy(item => item.CanonicalQuestionNumber).Select(item => item.Points).ToList() : null;
        return new OpenEndedSettingsResponse(key.ExamId, key.QuestionCount, key.MaximumScore, key.UpdatedAt, points);
    }

    public async Task<GradesResponse?> SaveGradeAsync(Guid examId, Guid studentId, OpenEndedGradeRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureCorrectableAsync(dbContext, exam, cancellationToken);
        EnsureOpenEnded(exam);
        var reason = RequireReason(request.Reason);
        var key = await LoadKeyAsync(examId, cancellationToken);
        var studentExists = await dbContext.ExamImports.Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).AnyAsync(item => item.Id == studentId, cancellationToken);
        if (!studentExists) throw new KeyNotFoundException("Öğrenci bulunamadı.");
        if (!request.IsAbsent && (!request.RawScore.HasValue || request.RawScore < 0 || request.RawScore > key.MaximumScore)) throw new ArgumentException($"Not 0 ile {key.MaximumScore:0.##} arasında olmalıdır.");
        var result = await dbContext.ExamResults.Include(item => item.Adjustments).SingleOrDefaultAsync(item => item.ExamId == examId && item.ImportedStudentId == studentId, cancellationToken);
        var isCompleted = exam.Status == ExamStatus.Completed;
        if (isCompleted && (result is null || result.Status is GradeStatus.NotEntered or GradeStatus.Incomplete || request.IsAbsent)) throw new InvalidOperationException("Tamamlanmış sınavda yalnız notlandırılmış ya da sınava girmedi işaretlenmiş öğrencinin notu gerekçeli olarak girilebilir; yeni sonuç oluşturulamaz ve öğrenci sınava girmedi olarak işaretlenemez.");
        if (!request.IsAbsent && HasQuestionPoints(key)) throw new InvalidOperationException("Bu sınavda toplam not girilemez; puanları soru soru girin.");
        decimal? rawScore = request.IsAbsent ? null : OpenEndedScoreCalculator.Round(request.RawScore!.Value);
        if (result is not null && IsUnchanged(result, rawScore, key.MaximumScore, isCompleted)) return await gradeService.GetAsync(examId, cancellationToken);
        var removedScores = rawScore is null
            ? await dbContext.StudentQuestionScores.Where(item => item.ExamId == examId && item.ImportedStudentId == studentId).ToListAsync(cancellationToken)
            : [];
        if (removedScores.Count > 0 && !request.ConfirmScoreRemoval) throw new ScoreRemovalConfirmationRequiredException(new ScoreRemovalConfirmationResponse(removedScores.Count));
        if (result is null) { result = new ExamResult { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = studentId }; dbContext.ExamResults.Add(result); }
        var previousScore = result.AdjustedScore ?? result.RawScore ?? 0;
        var previousValue = result.Status == GradeStatus.Absent ? "Absent" : result.AdjustedScore.HasValue ? FormatScore(result.AdjustedScore.Value) : null;
        if (removedScores.Count > 0)
        {
            var scoresByQuestion = removedScores.ToDictionary(item => item.ExamQuestionId, item => item.Points);
            previousValue = DescribeScores(MixedExamState.ManualQuestions(key), result, scoresByQuestion, scoresByQuestion.Keys);
        }
        if (rawScore is null)
        {
            result.Status = GradeStatus.Absent;
            result.RawScore = null;
            result.ScaledScore = null;
            result.AdjustedScore = null;
            dbContext.StudentQuestionScores.RemoveRange(removedScores);
        }
        else
        {
            result.AdjustedScore = OpenEndedResultScoring.AdjustedFor(result, rawScore.Value, key.MaximumScore);
            if (!isCompleted || result.RawScore is null)
            {
                result.RawScore = rawScore;
                result.ScaledScore = OpenEndedScoreCalculator.Scale(rawScore.Value, key.MaximumScore);
            }
            result.Status = GradeStatus.Graded;
        }
        result.CalculatedAt = DateTime.UtcNow;
        result.UpdatedAt = DateTime.UtcNow;
        await ResultFinalizer.SyncAsync(result, policies, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (isCompleted) AddCorrection(result.Id, previousScore, result.AdjustedScore!.Value, reason);
        var newValue = result.AdjustedScore.HasValue ? FormatScore(result.AdjustedScore.Value) : "Absent";
        await auditLog.WriteAsync(AuditActions.OpenEndedGradeSaved, "ExamResult", result.Id, previousValue, newValue, reason, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await RefreshTermResultsAsync(exam.CourseId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await gradeService.GetAsync(examId, cancellationToken);
    }

    public async Task<OpenEndedGradeImportResponse?> ImportGradesAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        EnsureHasOpenSection(exam);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavda toplu not içe aktarılamaz; notları gerekçeli olarak tek tek düzeltin.");
        var key = await LoadKeyAsync(examId, cancellationToken);
        if (exam.EvaluationType == EvaluationType.Mixed || HasQuestionPoints(key))
        {
            var imported = await ImportQuestionScoresAsync(exam, key, content, fileName, cancellationToken);
            var current = await gradeService.GetAsync(examId, cancellationToken);
            return current is null ? null : new OpenEndedGradeImportResponse(current, imported.ImportedCount, imported.Issues);
        }
        var students = await dbContext.ExamImports.Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).ToDictionaryAsync(item => item.StudentNumber, StringComparer.Ordinal, cancellationToken);
        var rows = ParseGrades(content, fileName);
        var issues = new List<string>();
        var validRows = new Dictionary<string, (decimal Score, int Row)>();
        foreach (var row in rows)
        {
            if (validRows.ContainsKey(row.Number)) { issues.Add($"{row.RowNumber}. satır: Öğrenci numarası tekrar ediyor."); continue; }
            if (!students.ContainsKey(row.Number)) { issues.Add($"{row.RowNumber}. satır: Öğrenci sınıf listesinde bulunamadı."); continue; }
            if (row.Score is null || row.Score < 0 || row.Score > key.MaximumScore) { issues.Add($"{row.RowNumber}. satır: Not 0 ile {key.MaximumScore:0.##} arasında olmalıdır."); continue; }
            validRows[row.Number] = (row.Score.Value, row.RowNumber);
        }
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        foreach (var row in validRows)
        {
            var student = students[row.Key];
            var result = await dbContext.ExamResults.Include(item => item.Adjustments).SingleOrDefaultAsync(item => item.ExamId == examId && item.ImportedStudentId == student.Id, cancellationToken);
            if (result is null) { result = new ExamResult { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = student.Id }; dbContext.ExamResults.Add(result); }
            OpenEndedResultScoring.ApplyRawScore(result, OpenEndedScoreCalculator.Round(row.Value.Score), key.MaximumScore);
            result.CalculatedAt = DateTime.UtcNow;
            result.UpdatedAt = DateTime.UtcNow;
        }
        await auditLog.WriteAsync(AuditActions.OpenEndedGradesImported, "Exam", examId, null, $"Students={validRows.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var grades = await gradeService.GetAsync(examId, cancellationToken);
        return grades is null ? null : new OpenEndedGradeImportResponse(grades, validRows.Count, issues);
    }

    private static bool IsUnchanged(ExamResult result, decimal? rawScore, decimal maximumScore, bool isCompleted)
    {
        if (rawScore is null) return result.Status == GradeStatus.Absent;
        if (!isCompleted) return OpenEndedResultScoring.HasSameRawScore(result, rawScore.Value, maximumScore);
        if (result.Status != GradeStatus.Graded) return false;
        var isUnscaledRecord = result.ScaledScore is null && result.RawScore == rawScore && !OpenEndedResultScoring.HasHandGivenScore(result, maximumScore);
        return isUnscaledRecord || result.AdjustedScore == OpenEndedResultScoring.AdjustedFor(result, rawScore.Value, maximumScore);
    }

    private Task RefreshTermResultsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return new TermResultFreezer(dbContext, policies).RefreshCourseAsync(courseId, auditLog, cancellationToken);
    }

    private void AddCorrection(Guid examResultId, decimal previousScore, decimal newScore, string reason)
    {
        var userId = currentUser.Get().Id ?? throw new InvalidOperationException("Oturum kullanıcısı bulunamadı.");
        dbContext.GradeAdjustments.Add(new GradeAdjustment
        {
            Id = Guid.NewGuid(),
            ExamResultId = examResultId,
            UserId = userId,
            Type = GradeAdjustmentType.ManualOverride,
            Amount = newScore - previousScore,
            PreviousScore = previousScore,
            NewScore = newScore,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task<Exam?> GetAccessibleExamAsync(Guid examId, bool edit, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        var allowed = edit
            ? await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)
            : await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken);
        if (allowed && !edit) await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, exam.CourseId, cancellationToken);
        return allowed ? exam : null;
    }

    private static string RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Açık uçlu not girişi için gerekçe girilmelidir.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Gerekçe en fazla 1000 karakter olabilir.");
        return trimmed;
    }

    private static string FormatScore(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void EnsureOpenEnded(Exam exam)
    {
        if (exam.EvaluationType != EvaluationType.OpenEnded) throw new InvalidOperationException("Bu işlem yalnızca açık uçlu sınavlarda kullanılabilir.");
    }

    private static void EnsureHasOpenSection(Exam exam)
    {
        if (exam.EvaluationType == EvaluationType.MultipleChoice) throw new InvalidOperationException("Bu işlem yalnızca açık uçlu ve karma sınavlarda kullanılabilir.");
    }

    private static IReadOnlyCollection<GradeRow> ParseGrades(Stream content, string fileName)
    {
        try
        {
            using var workbook = new XLWorkbook(content);
            var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new ArgumentException("XLSX dosyasında çalışma sayfası bulunamadı.");
            var range = sheet.RangeUsed() ?? throw new ArgumentException("Not dosyası boş.");
            var headers = FindHeaders(range);
            var rows = new List<GradeRow>();
            for (var row = headers.Row + 1; row <= range.LastRow().RowNumber(); row++)
            {
                var number = sheet.Cell(row, headers.NumberColumn).GetFormattedString().Trim();
                var scoreText = sheet.Cell(row, headers.ScoreColumn).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(number) && string.IsNullOrWhiteSpace(scoreText)) continue;
                var parsed = decimal.TryParse(scoreText, System.Globalization.NumberStyles.Number, new System.Globalization.CultureInfo("tr-TR"), out var score) || decimal.TryParse(scoreText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out score) ? score : (decimal?)null;
                rows.Add(new GradeRow(number, parsed, row));
            }
            return rows;
        }
        catch (ArgumentException) { throw; }
        catch (Exception exception) { throw new ArgumentException($"{Path.GetFileName(fileName)} geçerli bir açık uçlu not dosyası olarak okunamadı.", exception); }
    }

    private static (int Row, int NumberColumn, int ScoreColumn) FindHeaders(IXLRange range)
    {
        for (var row = range.FirstRow().RowNumber(); row <= Math.Min(range.LastRow().RowNumber(), range.FirstRow().RowNumber() + 10); row++)
        {
            var columns = range.Worksheet.Row(row).CellsUsed().ToDictionary(item => Normalize(item.GetFormattedString()), item => item.Address.ColumnNumber);
            var number = columns.FirstOrDefault(item => item.Key is "öğrencinumarası" or "öğrencino" or "ogrencinumarasi" or "ogrencino" or "studentnumber").Value;
            var score = columns.FirstOrDefault(item => item.Key is "aldığınot" or "aldığınnot" or "sinavnotu" or "sınavnotu" or "not" or "grade" or "score").Value;
            if (number > 0 && score > 0) return (row, number, score);
        }
        throw new ArgumentException("Not dosyası başlıklarında öğrenci numarası ve aldığı not sütunları bulunamadı.");
    }

    private static string Normalize(string value) => value.Trim().ToLowerInvariant().Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
    private sealed record GradeRow(string Number, decimal? Score, int RowNumber);
}
