// Optik ve sınıf listesi dosyalarını doğrulayıp sınav import kayıtlarına dönüştürür.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SDS.Application.Imports;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class StudentDataImportService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IOpticalFileParser opticalFileParser, IClassListParser classListParser, IAuditLog auditLog) : IStudentDataImportService
{
    public async Task<ImportPreviewResponse> ImportAsync(Guid examId, Stream opticalFile, string opticalFileName, IReadOnlyCollection<ClassListFileInput> classListFiles, CancellationToken cancellationToken, bool confirmGradeRemoval = false)
    {
        var exam = await dbContext.Exams.Include(item => item.OpticalTemplateVersion).SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) throw new KeyNotFoundException("Sınav bulunamadı veya erişim yetkiniz yok.");
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedUploadMessage);
        if (exam.EvaluationType == EvaluationType.OpenEnded) throw new InvalidOperationException("Optik dosyası yalnızca çoktan seçmeli ve karma sınavlarda kullanılabilir.");
        var configuration = CreateConfiguration(exam.OpticalTemplateVersion);
        using var opticalBuffer = new MemoryStream();
        await opticalFile.CopyToAsync(opticalBuffer, cancellationToken);
        var opticalContent = opticalBuffer.ToArray();
        opticalBuffer.Position = 0;
        var opticalResult = await opticalFileParser.ParseAsync(opticalBuffer, configuration, cancellationToken);
        var classListResults = new List<(ClassListFileInput File, ClassListParseResult Result)>();
        foreach (var classListFile in classListFiles)
        {
            classListFile.Content.Position = 0;
            classListResults.Add((classListFile, await classListParser.ParseAsync(classListFile.Content, cancellationToken)));
        }
        var classListStudents = new List<ParsedStudent>();
        var issues = opticalResult.Issues.ToList();
        foreach (var classListResult in classListResults)
        {
            classListStudents.AddRange(classListResult.Result.Students.Select(student => student with { SourceFileName = SafeFileName(classListResult.File.FileName) }));
            issues.AddRange(classListResult.Result.Issues.Select(issue => issue with { Message = $"{SafeFileName(classListResult.File.FileName)}: {issue.Message}" }));
        }
        var duplicateStudents = classListStudents.GroupBy(item => item.StudentNumber, StringComparer.Ordinal).Where(group => group.Count() > 1).ToList();
        issues.AddRange(duplicateStudents.Select(group => new ImportIssue("classList", null, $"Mükerrer öğrenci numarası {group.Key} birden fazla sınıf listesinde bulundu.")));
        classListStudents = classListStudents.GroupBy(item => item.StudentNumber, StringComparer.Ordinal).Select(group => group.First()).ToList();
        var classNumbers = classListStudents.Select(item => item.StudentNumber).ToHashSet(StringComparer.Ordinal);
        issues.AddRange(opticalResult.Records.Where(item => item.IsValid && !item.IsAnswerKey && !classNumbers.Contains(item.StudentNumber)).Select(item => new ImportIssue("matching", item.LineNumber, "Optik kaydındaki öğrenci numarası sınıf listesinde bulunamadı.")));
        issues.AddRange(CreateExamTypeWarnings(opticalResult.Records, exam));
        var suggestion = opticalResult.Records.Any(item => item.IsValid && !item.IsAnswerKey)
            ? null
            : await OpticalTemplateSuggestionFinder.FindAsync(dbContext, opticalFileParser, exam, opticalContent, classNumbers, CreateConfiguration, cancellationToken);
        var (import, replacement) = await ReplaceImportAsync(exam, classListStudents, issues, confirmGradeRemoval, async (target, roster, kept) =>
        {
            await roster.ResetCalculatedResultsAsync(kept, cancellationToken);
            target.OpticalFileName = SafeFileName(opticalFileName);
            target.ClassListFileName = string.Join(", ", classListFiles.Select(item => SafeFileName(item.FileName)));
            target.TotalOpticalRecordCount = opticalResult.Records.Count;
            target.ValidOpticalRecordCount = opticalResult.Records.Count(item => item.IsValid);
            target.InvalidOpticalRecordCount = opticalResult.Records.Count(item => !item.IsValid);
            dbContext.OpticalExamRecords.AddRange(opticalResult.Records.Select(item => new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = target.Id, LineNumber = item.LineNumber, StudentNumber = item.StudentNumber, StudentName = item.StudentName, BookletType = item.BookletType, Answers = item.Answers, IsValid = item.IsValid, IsAnswerKey = item.IsAnswerKey, ExamTypeValue = item.ExamTypeValue, ErrorMessage = item.ErrorMessage }));
        }, cancellationToken);
        await using var transaction = replacement.Transaction;
        await auditLog.WriteAsync(AuditActions.FilesImported, "Exam", examId, null, $"OpticalRecords={import.TotalOpticalRecordCount};Students={classListStudents.Count};Issues={issues.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return WithRemoval(ToResponse(import, opticalResult.Records, classListStudents, issues), replacement.Removal) with { TemplateSuggestion = suggestion };
    }

    public async Task<ImportPreviewResponse> ImportClassListAsync(Guid examId, IReadOnlyCollection<ClassListFileInput> classListFiles, CancellationToken cancellationToken, bool confirmGradeRemoval = false)
    {
        var exam = await dbContext.Exams.SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) throw new KeyNotFoundException("Sınav bulunamadı veya erişim yetkiniz yok.");
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, CompletedUploadMessage);
        if (exam.EvaluationType != EvaluationType.OpenEnded) throw new InvalidOperationException("Bu sınıf listesi akışı yalnızca açık uçlu sınavlarda kullanılabilir.");
        if (classListFiles.Count is < 1 or > 2) throw new ArgumentException("En az bir, en fazla iki sınıf listesi yükleyebilirsiniz.");
        var parsedStudents = new List<ParsedStudent>();
        var issues = new List<ImportIssue>();
        foreach (var file in classListFiles)
        {
            file.Content.Position = 0;
            var parsed = await classListParser.ParseAsync(file.Content, cancellationToken);
            parsedStudents.AddRange(parsed.Students.Select(student => student with { SourceFileName = SafeFileName(file.FileName) }));
            issues.AddRange(parsed.Issues.Select(issue => issue with { Message = $"{SafeFileName(file.FileName)}: {issue.Message}" }));
        }
        var duplicateNumbers = parsedStudents.GroupBy(item => item.StudentNumber, StringComparer.Ordinal).Where(group => group.Count() > 1).ToList();
        issues.AddRange(duplicateNumbers.Select(group => new ImportIssue("classList", null, $"Mükerrer öğrenci numarası {group.Key} birden fazla sınıf listesinde bulundu.")));
        var uniqueStudents = parsedStudents.GroupBy(item => item.StudentNumber, StringComparer.Ordinal).Select(group => group.First()).ToList();
        var (import, replacement) = await ReplaceImportAsync(exam, uniqueStudents, issues, confirmGradeRemoval, (target, _, _) =>
        {
            target.OpticalFileName = string.Empty;
            target.ClassListFileName = string.Join(", ", classListFiles.Select(item => SafeFileName(item.FileName)));
            target.TotalOpticalRecordCount = 0;
            target.ValidOpticalRecordCount = 0;
            target.InvalidOpticalRecordCount = 0;
            return Task.CompletedTask;
        }, cancellationToken);
        await using var transaction = replacement.Transaction;
        await auditLog.WriteAsync(AuditActions.ClassListImported, "Exam", examId, null, $"Students={uniqueStudents.Count};Issues={issues.Count}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return WithRemoval(ToResponse(import, [], uniqueStudents, issues), replacement.Removal);
    }

    public async Task<bool?> RemoveAsync(Guid examId, string fileType, string? fileName, CancellationToken cancellationToken, bool confirmGradeRemoval = false)
    {
        var exam = await dbContext.Exams.SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınavın yüklenen dosyaları kaldırılamaz. Not değişikliği gerekiyorsa gerekçeli not düzeltmesi kullanın.");
        var import = await dbContext.ExamImports.Include(item => item.ImportedStudents).Include(item => item.OpticalExamRecords).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        if (import is null) return true;
        if (!string.Equals(fileType, "optical", StringComparison.OrdinalIgnoreCase) && !string.Equals(fileType, "classList", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Dosya türü optical veya classList olmalıdır.");
        var isOptical = string.Equals(fileType, "optical", StringComparison.OrdinalIgnoreCase);
        var names = import.ClassListFileName.Split(", ", StringSplitOptions.RemoveEmptyEntries).ToList();
        var targetName = isOptical || string.IsNullOrWhiteSpace(fileName) ? null : SafeFileName(fileName);
        if (targetName is not null && !names.Contains(targetName, StringComparer.Ordinal)) return false;
        List<ImportedStudent> removedStudents = isOptical ? [] : import.ImportedStudents.Where(item => targetName is null || item.SourceFileName == targetName).ToList();
        var roster = await ImportRoster.LoadAsync(dbContext, exam, cancellationToken);
        roster.EnsureRemovalConfirmed(removedStudents, confirmGradeRemoval);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ResetMatchingAsync(exam, cancellationToken);
        if (isOptical)
        {
            dbContext.OpticalExamRecords.RemoveRange(import.OpticalExamRecords);
            import.OpticalFileName = string.Empty;
            import.TotalOpticalRecordCount = 0;
            import.ValidOpticalRecordCount = 0;
            import.InvalidOpticalRecordCount = 0;
        }
        else
        {
            await roster.RemoveAsync(removedStudents, auditLog, cancellationToken);
            import.ClassListFileName = targetName is null ? string.Empty : string.Join(", ", names.Where(name => !string.Equals(name, targetName, StringComparison.Ordinal)));
        }
        await auditLog.WriteAsync(AuditActions.FilesRemoved, "Exam", examId, fileType.ToLowerInvariant(), null, null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<(ExamImport Import, ImportReplacement Replacement)> ReplaceImportAsync(
        Exam exam,
        IReadOnlyCollection<ParsedStudent> students,
        IReadOnlyCollection<ImportIssue> issues,
        bool confirmGradeRemoval,
        Func<ExamImport, ImportRoster, IReadOnlyCollection<ImportedStudent>, Task> apply,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.ExamImports.Include(item => item.ImportedStudents).Include(item => item.OpticalExamRecords).Include(item => item.ValidationIssues).SingleOrDefaultAsync(item => item.ExamId == exam.Id, cancellationToken);
        var incoming = students.ToDictionary(item => item.StudentNumber, StringComparer.Ordinal);
        List<ImportedStudent> current = existing is null ? [] : existing.ImportedStudents.ToList();
        var removed = current.Where(item => !incoming.ContainsKey(item.StudentNumber)).ToList();
        var kept = current.Where(item => incoming.ContainsKey(item.StudentNumber)).ToList();
        var roster = await ImportRoster.LoadAsync(dbContext, exam, cancellationToken);
        var removal = roster.EnsureRemovalConfirmed(removed, confirmGradeRemoval);
        var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await ResetMatchingAsync(exam, cancellationToken);
            await roster.RemoveAsync(removed, auditLog, cancellationToken);
            var import = existing ?? new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id };
            if (existing is null)
            {
                dbContext.ExamImports.Add(import);
            }
            else
            {
                dbContext.OpticalExamRecords.RemoveRange(existing.OpticalExamRecords);
                dbContext.ImportValidationIssues.RemoveRange(existing.ValidationIssues);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            foreach (var student in kept) CopyStudent(incoming[student.StudentNumber], student);
            var keptNumbers = kept.Select(item => item.StudentNumber).ToHashSet(StringComparer.Ordinal);
            foreach (var parsed in students.Where(item => !keptNumbers.Contains(item.StudentNumber)))
            {
                var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = parsed.StudentNumber };
                CopyStudent(parsed, student);
                dbContext.ImportedStudents.Add(student);
            }
            dbContext.ImportValidationIssues.AddRange(issues.Select(item => new ImportValidationIssue { Id = Guid.NewGuid(), ExamImportId = import.Id, Source = item.Source, RowNumber = item.RowNumber, Message = item.Message }));
            import.CreatedAt = DateTime.UtcNow;
            await apply(import, roster, kept);
            return (import, new ImportReplacement(transaction, removal));
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private async Task ResetMatchingAsync(Exam exam, CancellationToken cancellationToken)
    {
        dbContext.StudentMatches.RemoveRange(await dbContext.StudentMatches.Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken));
        exam.MatchingCalculated = false;
        exam.MatchingConfirmed = false;
        exam.MatchingUpdatedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void CopyStudent(ParsedStudent source, ImportedStudent target)
    {
        target.FirstName = source.FirstName;
        target.LastName = source.LastName;
        target.SourceFileName = source.SourceFileName;
        target.RowNumber = source.RowNumber;
    }

    private static ImportPreviewResponse WithRemoval(ImportPreviewResponse response, GradeRemovalConfirmationResponse removal) => response with
    {
        RemovedUngradedStudentCount = removal.UngradedStudentCount,
        RemovedGradedStudentCount = removal.GradedStudentCount
    };

    private sealed record ImportReplacement(IDbContextTransaction Transaction, GradeRemovalConfirmationResponse Removal);

    public async Task<ImportPreviewResponse?> GetPreviewAsync(Guid examId, CancellationToken cancellationToken)
    {
        var import = await GetAccessibleImportAsync(examId, cancellationToken);
        return import is null ? null : ToResponse(import, import.OpticalExamRecords.Select(ToParsedRecord).ToList(), import.ImportedStudents.Select(item => new ParsedStudent(item.RowNumber, item.StudentNumber, item.FirstName, item.LastName, item.SourceFileName)).ToList(), import.ValidationIssues.Select(item => new ImportIssue(item.Source, item.RowNumber, item.Message)).ToList());
    }

    public async Task<IReadOnlyCollection<ImportIssue>?> GetIssuesAsync(Guid examId, CancellationToken cancellationToken)
    {
        var import = await GetAccessibleImportAsync(examId, cancellationToken);
        return import?.ValidationIssues.Where(item => item.Source != ExamTypeWarningSource).Select(item => new ImportIssue(item.Source, item.RowNumber, item.Message)).ToList();
    }

    public async Task<IReadOnlyCollection<OpticalRecordResponse>?> GetOpticalRecordsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var import = await GetAccessibleImportAsync(examId, cancellationToken);
        return import?.OpticalExamRecords.OrderBy(item => item.LineNumber).Select(item =>
        {
            var importedStudent = item.IsAnswerKey ? null : import.ImportedStudents.FirstOrDefault(candidate => string.Equals(candidate.StudentNumber.Trim(), item.StudentNumber.Trim(), StringComparison.Ordinal));
            var studentName = string.IsNullOrWhiteSpace(item.StudentName)
                ? importedStudent is null ? string.Empty : $"{importedStudent.FirstName} {importedStudent.LastName}".Trim()
                : item.StudentName;

            return new OpticalRecordResponse(item.Id, item.LineNumber, item.StudentNumber, studentName, item.BookletType, item.Answers, item.IsValid, item.ErrorMessage, item.IsAnswerKey, item.ExamTypeValue);
        }).ToList();
    }

    private async Task<ExamImport?> GetAccessibleImportAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, exam.CourseId, cancellationToken);
        return await dbContext.ExamImports.AsNoTracking().Include(item => item.OpticalExamRecords).Include(item => item.ImportedStudents).Include(item => item.ValidationIssues).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
    }

    private static OpticalFormConfigurationInput CreateConfiguration(OpticalTemplateVersion version)
    {
        return new OpticalFormConfigurationInput(
            version.StudentNumberStart,
            version.StudentNumberLength,
            version.StudentNameStart,
            version.StudentNameLength,
            version.BookletTypeStart,
            version.BookletTypeLength,
            version.ExamTypeStart,
            version.ExamTypeLength,
            version.AnswersStart,
            version.AnswersLength,
            OpticalEncodingNames.ToParserEncodingName(version.EncodingMode),
            version.BlankMarkChar,
            version.DoubleMarkChar);
    }

    private const string ExamTypeWarningSource = "examType";
    private const string CompletedUploadMessage = "Tamamlanmış sınava dosya yüklenemez. Not değişikliği gerekiyorsa gerekçeli not düzeltmesi kullanın.";

    private static IEnumerable<ImportIssue> CreateExamTypeWarnings(IReadOnlyCollection<ParsedOpticalRecord> records, Exam exam)
    {
        if (!exam.OpticalTemplateVersion.ExamTypeStart.HasValue) return [];
        var expectedValue = ExamTypeCodes.GetCode(exam.ExamType);
        if (expectedValue is null) return [];
        var mismatched = records
            .Where(item => item.IsValid && !item.IsAnswerKey && !string.Equals(item.ExamTypeValue, expectedValue, StringComparison.Ordinal))
            .ToList();
        if (mismatched.Count == 0) return [];
        var examTypeName = ExamTypeCodes.GetDisplayName(exam.ExamType);
        var foundValues = string.Join(", ", mismatched.Select(item => string.IsNullOrEmpty(item.ExamTypeValue) ? "boş" : $"\"{item.ExamTypeValue}\"").Distinct());
        var message = $"{mismatched.Count} optik satırında sınav türü alanı ({foundValues}) seçilen sınav türüyle ({examTypeName}, beklenen \"{expectedValue}\") uyuşmuyor. Dosyanın doğru sınava ait olduğunu kontrol edin.";
        return [new ImportIssue(ExamTypeWarningSource, mismatched[0].LineNumber, message)];
    }

    private static string SafeFileName(string fileName) => Path.GetFileName(fileName);
    private static ParsedOpticalRecord ToParsedRecord(OpticalExamRecord item) => new(item.LineNumber, item.StudentNumber, item.StudentName, item.BookletType, item.Answers, item.IsValid, item.ErrorMessage, item.IsAnswerKey, item.ExamTypeValue);
    private static ImportPreviewResponse ToResponse(ExamImport import, IReadOnlyCollection<ParsedOpticalRecord> records, IReadOnlyCollection<ParsedStudent> students, IReadOnlyCollection<ImportIssue> issues) => new(import.Id, import.OpticalFileName, import.ClassListFileName, import.ClassListFileName.Split(", ", StringSplitOptions.RemoveEmptyEntries), import.TotalOpticalRecordCount, import.ValidOpticalRecordCount, import.InvalidOpticalRecordCount, students.Count, records.Take(10).Select(item => new OpticalRecordPreview(item.LineNumber, item.StudentNumber, item.StudentName, item.BookletType, item.Answers, item.IsValid, item.ErrorMessage, item.IsAnswerKey, item.ExamTypeValue)).ToList(), students.Take(10).Select(item => new StudentPreview(item.RowNumber, item.StudentNumber, item.FirstName, item.LastName, item.SourceFileName)).ToList(), issues.Where(item => item.Source != ExamTypeWarningSource).ToList(), import.CreatedAt, issues.Where(item => item.Source == ExamTypeWarningSource).ToList());
}
