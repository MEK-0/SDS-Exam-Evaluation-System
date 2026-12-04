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

public sealed class OpenEndedService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IGradeService gradeService, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : IOpenEndedService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<OpenEndedSettingsResponse?> GetSettingsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, false, cancellationToken);
        if (exam is null) return null;
        EnsureOpenEnded(exam);
        var key = await dbContext.ExamAnswerKeys.AsNoTracking().SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        return key is null ? null : new OpenEndedSettingsResponse(examId, key.QuestionCount, key.MaximumScore, key.UpdatedAt);
    }

    public async Task<OpenEndedSettingsResponse?> SaveSettingsAsync(Guid examId, SaveOpenEndedSettingsRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        EnsureOpenEnded(exam);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın ayarları değiştirilemez.");
        if (request.QuestionCount <= 0 || request.MaximumScore <= 0) throw new ArgumentException("Soru sayısı ve maksimum puan pozitif olmalıdır.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existing = await dbContext.ExamAnswerKeys.Include(item => item.Questions).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        if (existing is not null && existing.QuestionCount == request.QuestionCount && existing.MaximumScore == request.MaximumScore) return new OpenEndedSettingsResponse(examId, existing.QuestionCount, existing.MaximumScore, existing.UpdatedAt);
        if (existing is not null) dbContext.ExamAnswerKeys.Remove(existing);
        var key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = examId, MaximumScore = request.MaximumScore, QuestionCount = request.QuestionCount, DynamicScoring = false, AllowMultipleAnswers = false, Status = AnswerKeyStatus.Validated, UpdatedAt = DateTime.UtcNow };
        key.Questions = Enumerable.Range(1, request.QuestionCount).Select(number => new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = number, Points = 0, Status = ExamQuestionStatus.Active }).ToList();
        dbContext.ExamAnswerKeys.Add(key);
        var results = await dbContext.ExamResults.Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        dbContext.ExamResults.RemoveRange(results);
        await auditLog.WriteAsync(AuditActions.OpenEndedSettingsSaved, "Exam", examId, null, $"Questions={request.QuestionCount};Max={FormatScore(request.MaximumScore)}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new OpenEndedSettingsResponse(examId, key.QuestionCount, key.MaximumScore, key.UpdatedAt);
    }

    public async Task<GradesResponse?> SaveGradeAsync(Guid examId, Guid studentId, OpenEndedGradeRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        EnsureOpenEnded(exam);
        var reason = RequireReason(request.Reason);
        var key = await dbContext.ExamAnswerKeys.AsNoTracking().SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken) ?? throw new InvalidOperationException("Önce açık uçlu sınav ayarlarını kaydedin.");
        var studentExists = await dbContext.ExamImports.Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).AnyAsync(item => item.Id == studentId, cancellationToken);
        if (!studentExists) throw new KeyNotFoundException("Öğrenci bulunamadı.");
        if (!request.IsAbsent && (!request.RawScore.HasValue || request.RawScore < 0 || request.RawScore > key.MaximumScore)) throw new ArgumentException($"Not 0 ile {key.MaximumScore:0.##} arasında olmalıdır.");
        var result = await dbContext.ExamResults.Include(item => item.Adjustments).SingleOrDefaultAsync(item => item.ExamId == examId && item.ImportedStudentId == studentId, cancellationToken);
        var isCompleted = exam.Status == ExamStatus.Completed;
        if (isCompleted && (result is null || result.Status == GradeStatus.NotEntered || request.IsAbsent)) throw new InvalidOperationException("Tamamlanmış sınavda yalnız notlandırılmış ya da sınava girmedi işaretlenmiş öğrencinin notu gerekçeli olarak girilebilir; yeni sonuç oluşturulamaz ve öğrenci sınava girmedi olarak işaretlenemez.");
        decimal? rawScore = request.IsAbsent ? null : OpenEndedScoreCalculator.Round(request.RawScore!.Value);
        if (result is not null && IsUnchanged(result, rawScore, key.MaximumScore, isCompleted)) return await gradeService.GetAsync(examId, cancellationToken);
        if (result is null) { result = new ExamResult { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = studentId }; dbContext.ExamResults.Add(result); }
        var previousScore = result.AdjustedScore ?? result.RawScore ?? 0;
        var previousValue = result.Status == GradeStatus.Absent ? "Absent" : result.AdjustedScore.HasValue ? FormatScore(result.AdjustedScore.Value) : null;
        if (rawScore is null)
        {
            result.Status = GradeStatus.Absent;
            result.RawScore = null;
            result.ScaledScore = null;
            result.AdjustedScore = null;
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
        if (isCompleted) AddCorrection(result.Id, previousScore, result.AdjustedScore!.Value, reason);
        var newValue = result.AdjustedScore.HasValue ? FormatScore(result.AdjustedScore.Value) : "Absent";
        await auditLog.WriteAsync(AuditActions.OpenEndedGradeSaved, "ExamResult", result.Id, previousValue, newValue, reason, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await gradeService.GetAsync(examId, cancellationToken);
    }

    public async Task<OpenEndedGradeImportResponse?> ImportGradesAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        EnsureOpenEnded(exam);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavda toplu not içe aktarılamaz; notları gerekçeli olarak tek tek düzeltin.");
        var key = await dbContext.ExamAnswerKeys.AsNoTracking().SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken) ?? throw new InvalidOperationException("Önce açık uçlu sınav ayarlarını kaydedin.");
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
            OpenEndedResultScoring.ApplyDraftEntry(result, OpenEndedScoreCalculator.Round(row.Value.Score), key.MaximumScore);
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
        var isUnscaledRecord = result.ScaledScore is null && result.RawScore == rawScore;
        return isUnscaledRecord || result.AdjustedScore == OpenEndedResultScoring.AdjustedFor(result, rawScore.Value, maximumScore);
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
