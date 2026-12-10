// Onaylı öğrenci eşleşmelerinden puan üretir ve not düzenlemelerini yönetir.
using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class GradeService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : IGradeService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<GradesResponse?> GetAsync(Guid examId, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, false, cancellationToken);
        return data is null ? null : ToResponse(data);
    }

    public async Task<GradesResponse?> CalculateAsync(Guid examId, CancellationToken cancellationToken)
    {
        var data = await LoadCalculationDataAsync(examId, cancellationToken);
        if (data is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, data.Exam.CourseId, cancellationToken);
        if (data.Exam.Status == ExamStatus.Completed) throw new InvalidOperationException("Tamamlanmış sınavın notları yeniden hesaplanamaz. Not değişikliği gerekiyorsa gerekçeli not düzeltmesi kullanın.");
        EnsureReady(data.Exam, data.AnswerKey);
        await using var ownTransaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var template = await dbContext.OpticalTemplateVersions.AsNoTracking().SingleAsync(item => item.Id == data.Exam.OpticalTemplateVersionId, cancellationToken);
        var existing = await dbContext.ExamResults.Include(item => item.Adjustments).Where(item => item.ExamId == examId).ToDictionaryAsync(item => item.ImportedStudentId, cancellationToken);
        var matches = data.Matches.Where(item => item.ImportedStudentId.HasValue).ToDictionary(item => item.ImportedStudentId!.Value);
        var booklets = data.AnswerKey!.Booklets.ToDictionary(item => item.BookletCode, StringComparer.OrdinalIgnoreCase);
        var neutralizedIds = await ManualOverrideState.GetNeutralizedIdsAsync(dbContext, existing.Values, cancellationToken);
        var isMixed = data.Exam.EvaluationType == EvaluationType.Mixed;
        var openQuestionCount = isMixed ? MixedExamState.ManualQuestions(data.AnswerKey).Count : 0;
        var openScores = (await dbContext.StudentQuestionScores.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken)).ToLookup(item => item.ImportedStudentId);
        foreach (var student in data.Students)
        {
            matches.TryGetValue(student.Id, out var match);
            existing.TryGetValue(student.Id, out var result);
            if (result is null)
            {
                result = new ExamResult { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = student.Id, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                dbContext.ExamResults.Add(result);
            }
            if (isMixed) result.ManualScore = openScores[student.Id].Sum(item => item.Points);
            if (match is null || match.Status == StudentMatchStatus.Absent || match.OpticalExamRecord is null)
            {
                result.RawScore = null;
                result.ScaledScore = null;
                result.AdjustedScore = null;
                result.Status = GradeStatus.Absent;
            }
            else if (isMixed && openScores[student.Id].Count() < openQuestionCount)
            {
                result.RawScore = null;
                result.ScaledScore = null;
                if (!ManualOverrideState.HasActiveOverride(result, neutralizedIds)) result.AdjustedScore = null;
                result.Status = GradeStatus.Incomplete;
            }
            else
            {
                if (!booklets.TryGetValue(match.OpticalExamRecord.BookletType.Trim(), out var booklet)) throw new InvalidOperationException($@"{student.StudentNumber} öğrencisinin kitapçığı için cevap anahtarı bulunamadı.");
                var rawScore = decimal.Round(CalculateScore(match.OpticalExamRecord.Answers, booklet, template) + result.ManualScore, 2, MidpointRounding.AwayFromZero);
                var scaledScore = decimal.Round(rawScore * 100m / data.AnswerKey!.MaximumScore, 2, MidpointRounding.AwayFromZero);
                result.RawScore = rawScore;
                result.ScaledScore = scaledScore;
                var isManuallyAdjusted = ManualOverrideState.HasActiveOverride(result, neutralizedIds);
                if (!isManuallyAdjusted || result.AdjustedScore is null)
                {
                    var bonus = result.Adjustments.Where(item => item.Type == GradeAdjustmentType.Bonus).Sum(item => item.Amount);
                    result.AdjustedScore = decimal.Round(Math.Clamp(scaledScore + bonus, 0, 100), 2, MidpointRounding.AwayFromZero);
                }
                result.Status = GradeStatus.Graded;
            }
            result.CalculatedAt = DateTime.UtcNow;
            result.UpdatedAt = DateTime.UtcNow;
        }
        await auditLog.WriteAsync(AuditActions.GradesRecalculated, "Exam", examId, null, $"Students={data.Students.Count}", null, cancellationToken, new AuditContext(CourseId: data.Exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        if (ownTransaction is not null) await ownTransaction.CommitAsync(cancellationToken);
        return await GetAsync(examId, cancellationToken);
    }

    public async Task<GradesResponse?> UpdateAsync(Guid examId, Guid importedStudentId, UpdateGradeRequest request, CancellationToken cancellationToken)
    {
        ValidateScore(request.AdjustedScore);
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        await TermWriteGuard.EnsureCorrectableAsync(dbContext, exam, cancellationToken);
        var reason = RequireReason(request.Reason);
        var result = await dbContext.ExamResults.Include(item => item.Exam).SingleOrDefaultAsync(item => item.ExamId == examId && item.ImportedStudentId == importedStudentId, cancellationToken);
        if (result is null) throw new KeyNotFoundException("Öğrenci notu bulunamadı.");
        if (result.Status == GradeStatus.Absent) throw new InvalidOperationException("Sınava girmeyen öğrencinin notu düzenlenemez.");
        if (result.Status is GradeStatus.NotEntered or GradeStatus.Incomplete) throw new InvalidOperationException("Öğrencinin notu henüz hesaplanmadı; önce puanları hesaplayın.");
        var next = decimal.Round(request.AdjustedScore, 2, MidpointRounding.AwayFromZero);
        if (result.AdjustedScore == next) return await GetAsync(examId, cancellationToken);
        var previous = result.AdjustedScore ?? result.RawScore ?? 0;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        result.AdjustedScore = next;
        result.UpdatedAt = DateTime.UtcNow;
        await SyncFinalizedAsync(result, cancellationToken);
        var adjustment = new GradeAdjustment { Id = Guid.NewGuid(), ExamResultId = result.Id, UserId = GetUserId(), Type = GradeAdjustmentType.ManualOverride, Amount = result.AdjustedScore.Value - previous, PreviousScore = previous, NewScore = result.AdjustedScore.Value, Reason = reason, CreatedAt = DateTime.UtcNow };
        dbContext.GradeAdjustments.Add(adjustment);
        await auditLog.WriteAsync(AuditActions.GradeAdjusted, "GradeAdjustment", adjustment.Id, FormatScore(previous), FormatScore(adjustment.NewScore), reason, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await RefreshTermResultsAsync(exam.CourseId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(examId, cancellationToken);
    }

    public async Task<GradesResponse?> AddBonusAsync(Guid examId, BonusRequest request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0) throw new ArgumentException("Bonus puanı sıfırdan büyük olmalıdır.");
        if (request.Amount > 100) throw new ArgumentException("Bonus puanı 100 değerini aşamaz.");
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey)) throw new ArgumentException("Bonus işlemi için işlem anahtarı gereklidir.");
        var data = await LoadAsync(examId, true, cancellationToken);
        if (data is null) return null;
        await TermWriteGuard.EnsureCorrectableAsync(dbContext, data.Exam, cancellationToken);
        var reason = RequireReason(request.Reason);
        var resultIds = data.Results.Where(item => request.ImportedStudentIds.Contains(item.ImportedStudentId) && item.Status == GradeStatus.Graded).Select(item => item.Id).ToList();
        if (resultIds.Count == 0) throw new ArgumentException("Bonus uygulanabilecek notlandırılmış öğrenci bulunamadı.");
        var operationPrefix = $"{request.IdempotencyKey}:";
        if (await dbContext.GradeAdjustments.AnyAsync(item => item.IdempotencyKey == request.IdempotencyKey || item.IdempotencyKey != null && item.IdempotencyKey.StartsWith(operationPrefix), cancellationToken)) return await GetAsync(examId, cancellationToken);
        var results = await dbContext.ExamResults.Where(item => resultIds.Contains(item.Id)).ToListAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        Guid? representativeId = null;
        foreach (var result in results)
        {
            var previous = result.AdjustedScore ?? result.RawScore ?? 0;
            var next = Math.Min(100, previous + request.Amount);
            result.AdjustedScore = decimal.Round(next, 2, MidpointRounding.AwayFromZero);
            result.UpdatedAt = DateTime.UtcNow;
            await SyncFinalizedAsync(result, cancellationToken);
            var adjustment = new GradeAdjustment { Id = Guid.NewGuid(), ExamResultId = result.Id, UserId = GetUserId(), Type = GradeAdjustmentType.Bonus, Amount = result.AdjustedScore.Value - previous, PreviousScore = previous, NewScore = result.AdjustedScore.Value, IdempotencyKey = $"{operationPrefix}{result.Id}", Reason = reason, CreatedAt = DateTime.UtcNow };
            dbContext.GradeAdjustments.Add(adjustment);
            representativeId ??= adjustment.Id;
        }
        await auditLog.WriteAsync(AuditActions.BonusApplied, AuditTargetTypes.GradeBonus, representativeId, null, $"Amount={FormatScore(request.Amount)};Students={results.Count}", reason, cancellationToken, new AuditContext(CourseId: data.Exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await RefreshTermResultsAsync(data.Exam.CourseId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(examId, cancellationToken);
    }

    public async Task<ProjectGradeImportResponse?> ImportProjectGradesAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, true, cancellationToken);
        if (data is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, data.Exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(data.Exam, "Tamamlanmış sınava proje notu içe aktarılamaz. Not değişikliği gerekiyorsa gerekçeli not düzeltmesi kullanın.");
        var rows = ParseProjectGrades(content, fileName);
        var students = data.Students.ToDictionary(item => item.StudentNumber, StringComparer.Ordinal);
        var issues = new List<string>();
        var validRows = new Dictionary<string, (decimal Score, int Row)>();
        foreach (var row in rows)
        {
            if (validRows.ContainsKey(row.Number)) { issues.Add($@"{row.RowNumber}. satır: Öğrenci numarası tekrar ediyor."); continue; }
            if (!students.ContainsKey(row.Number)) { issues.Add($@"{row.RowNumber}. satır: Öğrenci sınıf listesinde bulunamadı."); continue; }
            if (row.Score is null || row.Score < 0 || row.Score > 100) { issues.Add($@"{row.RowNumber}. satır: Proje notu 0 ile 100 arasında olmalıdır."); continue; }
            validRows[row.Number] = (row.Score.Value, row.RowNumber);
        }
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        foreach (var row in validRows)
        {
            var student = students[row.Key];
            var existing = await dbContext.ProjectGradeImports.SingleOrDefaultAsync(item => item.ExamId == examId && item.ImportedStudentId == student.Id, cancellationToken);
            if (existing is null) dbContext.ProjectGradeImports.Add(new ProjectGradeImport { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = student.Id, ProjectScore = row.Value.Score, SourceFileName = Path.GetFileName(fileName), RowNumber = row.Value.Row, ImportedAt = DateTime.UtcNow });
            else { existing.ProjectScore = row.Value.Score; existing.SourceFileName = Path.GetFileName(fileName); existing.RowNumber = row.Value.Row; existing.ImportedAt = DateTime.UtcNow; }
        }
        await auditLog.WriteAsync(AuditActions.ProjectGradesImported, "Exam", examId, null, $"Students={validRows.Count}", null, cancellationToken, new AuditContext(CourseId: data.Exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var refreshed = await LoadAsync(examId, false, cancellationToken);
        return refreshed is null ? null : new ProjectGradeImportResponse(ToResponse(refreshed), validRows.Count, issues);
    }

    public async Task<GradeSummaryResponse?> GetSummaryAsync(Guid examId, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, false, cancellationToken);
        return data is null ? null : ToResponse(data).Summary;
    }

    public async Task<ReportFile?> ExportAsync(Guid examId, ReportFormat format, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, false, cancellationToken);
        if (data is null) return null;
        var course = await ReportCourseReader.ReadAsync(dbContext, data.Exam.CourseId, cancellationToken);
        var examType = ExamTypeCodes.GetDisplayName(data.Exam.ExamType);
        var input = new GradeListReportInput(course, examType, data.Exam.ExamDate, ReportCourseReader.Today(), ToResponse(data));
        return new ReportFile(
            ReportRenderer.Render(GradeListReportBuilder.Build(input), format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, course.CourseCode, examType, "not-listesi"));
    }

    private async Task<GradeData?> LoadAsync(Guid examId, bool edit, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, edit, cancellationToken);
        if (exam is null) return null;
        var results = await dbContext.ExamResults.AsNoTracking().Include(item => item.Adjustments).Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        foreach (var result in results) CalculationMethod.EnsureSupported(result.MethodVersion);
        var students = await dbContext.ExamImports.Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).AsNoTracking().ToListAsync(cancellationToken);
        var projectGrades = await dbContext.ProjectGradeImports.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var calculatedAt = results.Where(item => item.Status != GradeStatus.NotEntered).Max(item => (DateTime?)item.CalculatedAt);
        var pendingCount = await dbContext.QuestionCancellationSuggestions.CountAsync(item => item.ExamId == examId && item.Status == CancellationSuggestionStatus.Pending, cancellationToken);
        var maximumScore = await dbContext.ExamAnswerKeys.Where(item => item.ExamId == examId).Select(item => (decimal?)item.MaximumScore).SingleOrDefaultAsync(cancellationToken) ?? 100m;
        var thresholds = (await policies.GetForCourseAsync(exam.CourseId, cancellationToken)).Thresholds;
        var neutralizedIds = await ManualOverrideState.GetNeutralizedIdsAsync(dbContext, results, cancellationToken);
        IReadOnlyList<Guid> conflicts = exam.EvaluationType == EvaluationType.Mixed && exam.Status != ExamStatus.Completed
            ? await MixedExamState.GetConflictStudentIdsAsync(dbContext, examId, cancellationToken)
            : [];
        return new GradeData(exam, students, results, projectGrades, calculatedAt, pendingCount, maximumScore, thresholds, neutralizedIds, conflicts);
    }

    private async Task<CalculationData?> LoadCalculationDataAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetAccessibleExamAsync(examId, true, cancellationToken);
        if (exam is null) return null;
        var answerKey = await dbContext.ExamAnswerKeys.AsNoTracking().Include(item => item.Questions).Include(item => item.Booklets).ThenInclude(item => item.Questions).ThenInclude(item => item.ExamQuestion).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var import = await dbContext.ExamImports.AsNoTracking().Include(item => item.ImportedStudents).Include(item => item.OpticalExamRecords).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        if (import is null) throw new InvalidOperationException("Puanlama için dosya import işlemi tamamlanmalıdır.");
        var matches = await dbContext.StudentMatches.AsNoTracking().Include(item => item.OpticalExamRecord).Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        return new CalculationData(exam, answerKey, import.ImportedStudents.ToList(), matches);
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

    private static void EnsureReady(Exam exam, ExamAnswerKey? answerKey)
    {
        if (exam.EvaluationType == EvaluationType.OpenEnded) throw new InvalidOperationException("Puanlama yalnızca çoktan seçmeli ve karma sınavlarda kullanılabilir.");
        if (answerKey is null || answerKey.Status != AnswerKeyStatus.Validated) throw new InvalidOperationException("Puanlama için cevap anahtarı doğrulanmalıdır.");
        if (!exam.MatchingConfirmed) throw new InvalidOperationException("Puanlama için öğrenci eşleştirmesi onaylanmalıdır.");
    }

    internal static decimal CalculateScore(string answers, ExamBooklet booklet, OpticalTemplateVersion template)
    {
        var earned = 0m;
        var total = 0m;
        var deducted = 0m;
        foreach (var question in booklet.Questions.Where(item => item.ExamQuestion.Source == QuestionScoreSource.Optical))
        {
            var points = question.Points ?? question.ExamQuestion.Points;
            total += points;
            if (question.Status == ExamQuestionStatus.Cancelled)
            {
                if (question.CancellationPolicy == QuestionCancellationPolicy.DeductAndScale) deducted += points;
                else earned += points;
                continue;
            }
            var answer = ReadAnswer(answers, question.DisplayQuestionNumber, template);
            var accepted = question.AcceptedAnswers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (answer.Length > 0 && accepted.Contains(answer, StringComparer.OrdinalIgnoreCase)) earned += points;
        }
        if (deducted == 0) return earned;
        var effectiveTotal = total - deducted;
        return effectiveTotal <= 0 ? 0 : earned * total / effectiveTotal;
    }

    private static string ReadAnswer(string answers, int questionNumber, OpticalTemplateVersion template)
    {
        var index = questionNumber - 1;
        if (index < 0 || index >= answers.Length) return string.Empty;
        var mark = answers[index];
        if (mark == template.DoubleMarkChar || mark == template.BlankMarkChar) return string.Empty;
        return mark.ToString().Trim().ToUpperInvariant();
    }

    private Task RefreshTermResultsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return new TermResultFreezer(dbContext, policies).RefreshCourseAsync(courseId, auditLog, cancellationToken);
    }

    private Task SyncFinalizedAsync(ExamResult result, CancellationToken cancellationToken) => ResultFinalizer.SyncAsync(result, policies, cancellationToken);

    private static string RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Not değişikliği için gerekçe girilmelidir.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Gerekçe en fazla 1000 karakter olabilir.");
        return trimmed;
    }

    private static string FormatScore(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void ValidateScore(decimal score)
    {
        if (score is < 0 or > 100) throw new ArgumentException("Düzeltilmiş puan 0 ile 100 arasında olmalıdır.");
    }

    private static GradesResponse ToResponse(GradeData data) => ToResponse(data.Results, data.Students, data.ProjectGrades, data.CalculatedAt, data.PendingSuggestionCount, data.MaximumScore, data.Thresholds, data.Exam.Status == ExamStatus.Completed, data.NeutralizedAdjustmentIds) with { ManualScoreConflictStudentIds = data.ManualScoreConflictStudentIds };

    private static GradesResponse ToResponse(IReadOnlyCollection<ExamResult> results, IReadOnlyCollection<ImportedStudent> students, IReadOnlyCollection<ProjectGradeImport> projectGrades, DateTime? calculatedAt, int pendingSuggestionCount, decimal maximumScore, GradeThresholds thresholds, bool isCompleted, IReadOnlySet<Guid> neutralizedIds)
    {
        var resultMap = results.ToDictionary(item => item.ImportedStudentId);
        var projectMap = projectGrades.ToDictionary(item => item.ImportedStudentId);
        var rows = students.Select(student =>
        {
            resultMap.TryGetValue(student.Id, out var result);
            var status = result?.Status ?? GradeStatus.NotEntered;
            projectMap.TryGetValue(student.Id, out var project);
            var score = status == GradeStatus.Graded ? result?.ReportedScore ?? result?.RawScore : null;
            var letter = result?.FinalizedAt != null ? result.FinalizedLetterGrade : GradeLetterCalculator.Calculate(score, thresholds);
            return new GradeRowResponse(result?.Id ?? Guid.Empty, student.Id, student.StudentNumber, $@"{student.FirstName} {student.LastName}".Trim(), result?.RawScore, result?.ReportedScore, result?.Adjustments.Sum(item => item.Amount) ?? 0, project?.ProjectScore, status, result?.UpdatedAt ?? DateTime.MinValue, letter, result?.ScaledScore, result is not null && ManualOverrideState.HasActiveOverride(result, neutralizedIds));
        }).OrderBy(item => item.StudentNumber, StringComparer.Ordinal).ToList();
        var scores = rows.Where(item => item.Status == GradeStatus.Graded && item.AdjustedScore.HasValue).Select(item => item.AdjustedScore!.Value).OrderBy(item => item).ToList();
        decimal? average = scores.Count == 0 ? null : scores.Average();
        decimal? median = scores.Count == 0 ? null : scores.Count % 2 == 1 ? scores[scores.Count / 2] : (scores[scores.Count / 2 - 1] + scores[scores.Count / 2]) / 2;
        double? variance = scores.Count == 0 ? null : scores.Sum(score => Math.Pow((double)(score - average!.Value), 2)) / scores.Count;
        return new GradesResponse(rows, new GradeSummaryResponse(rows.Count, scores.Count, rows.Count(item => item.Status == GradeStatus.Absent), average, median, variance is null ? null : (decimal)Math.Sqrt(variance.Value), scores.Count == 0 ? null : scores.Max(), scores.Count == 0 ? null : scores.Min()), calculatedAt, pendingSuggestionCount, maximumScore, rows.Where(item => item.IsManuallyAdjusted).Select(item => item.ImportedStudentId).ToList(), isCompleted, results.Max(item => item.FinalizedAt));
    }

    private static IReadOnlyCollection<ProjectRow> ParseProjectGrades(Stream content, string fileName)
    {
        try
        {
            using var workbook = new XLWorkbook(content);
            var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new ArgumentException("XLSX dosyasında çalışma sayfası bulunamadı.");
            var range = sheet.RangeUsed() ?? throw new ArgumentException("Proje notu dosyası boş.");
            var headers = FindHeaders(range);
            var rows = new List<ProjectRow>();
            for (var row = headers.Row + 1; row <= range.LastRow().RowNumber(); row++)
            {
                var number = sheet.Cell(row, headers.NumberColumn).GetFormattedString().Trim();
                var scoreText = sheet.Cell(row, headers.ScoreColumn).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(number) && string.IsNullOrWhiteSpace(scoreText)) continue;
                decimal? score = decimal.TryParse(scoreText, System.Globalization.NumberStyles.Number, new System.Globalization.CultureInfo("tr-TR"), out var value) || decimal.TryParse(scoreText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : null;
                rows.Add(new ProjectRow(number, score, row));
            }
            return rows;
        }
        catch (ArgumentException) { throw; }
        catch (Exception exception) { throw new ArgumentException($@"{Path.GetFileName(fileName)} geçerli bir proje notu dosyası olarak okunamadı.", exception); }
    }

    private static (int Row, int NumberColumn, int ScoreColumn) FindHeaders(IXLRange range)
    {
        for (var row = range.FirstRow().RowNumber(); row <= Math.Min(range.LastRow().RowNumber(), range.FirstRow().RowNumber() + 10); row++)
        {
            var columns = range.Worksheet.Row(row).CellsUsed().ToDictionary(item => Normalize(item.GetFormattedString()), item => item.Address.ColumnNumber);
            var number = columns.FirstOrDefault(item => item.Key is "öğrencinumarası" or "öğrencino" or "ogrencinumarasi" or "ogrencino" or "studentnumber").Value;
            var score = columns.FirstOrDefault(item => item.Key is "projenotu" or "projeskoru" or "projectgrade" or "projectscore" or "sinavnotu" or "sinavpuan" or "eknot" or "ekpuan").Value;
            if (number > 0 && score > 0) return (row, number, score);
        }
        throw new ArgumentException("Proje notu başlıklarında öğrenci numarası ve proje notu sütunları bulunamadı.");
    }

    private static string Normalize(string value) => value.Trim().ToLowerInvariant().Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
    private Guid GetUserId() => currentUser.Get().Id ?? throw new InvalidOperationException("Oturum kullanıcısı bulunamadı.");
    private sealed record GradeData(Exam Exam, IReadOnlyCollection<ImportedStudent> Students, IReadOnlyCollection<ExamResult> Results, IReadOnlyCollection<ProjectGradeImport> ProjectGrades, DateTime? CalculatedAt, int PendingSuggestionCount, decimal MaximumScore, GradeThresholds Thresholds, IReadOnlySet<Guid> NeutralizedAdjustmentIds, IReadOnlyList<Guid> ManualScoreConflictStudentIds);
    private sealed record CalculationData(Exam Exam, ExamAnswerKey? AnswerKey, IReadOnlyCollection<ImportedStudent> Students, IReadOnlyCollection<StudentMatch> Matches);
    private sealed record ProjectRow(string Number, decimal? Score, int RowNumber);
}
