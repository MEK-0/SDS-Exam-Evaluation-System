// Dosya ayrıştırma sonuçlarını ve import önizleme modellerini tanımlar.
using SDS.Application.Common;

namespace SDS.Application.Imports;

public sealed record OpticalFormConfigurationInput(
    int StudentNumberStart,
    int StudentNumberLength,
    int? StudentNameStart,
    int? StudentNameLength,
    int BookletTypeStart,
    int BookletTypeLength,
    int? ExamTypeStart,
    int? ExamTypeLength,
    int AnswersStart,
    int AnswersLength,
    string EncodingName,
    char BlankMarkChar = ' ',
    char DoubleMarkChar = '*');

public sealed record ParsedOpticalRecord(int LineNumber, string StudentNumber, string StudentName, string BookletType, string Answers, bool IsValid, string? ErrorMessage, bool IsAnswerKey = false, string ExamTypeValue = "", int BlankMarkCount = 0, int DoubleMarkCount = 0);
public sealed record OpticalParseResult(IReadOnlyCollection<ParsedOpticalRecord> Records, IReadOnlyCollection<ImportIssue> Issues);
public sealed record ParsedStudent(int RowNumber, string StudentNumber, string FirstName, string LastName, string SourceFileName = "");
public sealed record ClassListParseResult(IReadOnlyCollection<ParsedStudent> Students, IReadOnlyCollection<ImportIssue> Issues);
public sealed record ImportIssue(string Source, int? RowNumber, string Message);
public sealed record ClassListFileInput(Stream Content, string FileName);
public sealed record ImportPreviewResponse(Guid ImportId, string OpticalFileName, string ClassListFileName, IReadOnlyCollection<string> ClassListFileNames, int TotalOpticalRecordCount, int ValidOpticalRecordCount, int InvalidOpticalRecordCount, int StudentCount, IReadOnlyCollection<OpticalRecordPreview> OpticalRecords, IReadOnlyCollection<StudentPreview> Students, IReadOnlyCollection<ImportIssue> Issues, DateTime CreatedAt, IReadOnlyCollection<ImportIssue> Warnings, int RemovedUngradedStudentCount = 0, int RemovedGradedStudentCount = 0, OpticalTemplateSuggestion? TemplateSuggestion = null);
public sealed record OpticalTemplateSuggestion(Guid TemplateId, string TemplateName, int VersionNo, int ValidRecordCount, int TotalRecordCount, int MatchedStudentCount, string Message);
public sealed record OpticalRecordPreview(int LineNumber, string StudentNumber, string StudentName, string BookletType, string Answers, bool IsValid, string? ErrorMessage, bool IsAnswerKey = false, string ExamTypeValue = "");
public sealed record StudentPreview(int RowNumber, string StudentNumber, string FirstName, string LastName, string SourceFileName);
public sealed record OpticalRecordResponse(Guid Id, int LineNumber, string StudentNumber, string StudentName, string BookletType, string Answers, bool IsValid, string? ErrorMessage, bool IsAnswerKey = false, string ExamTypeValue = "");

public sealed record GradeRemovalConfirmationResponse(int GradedStudentCount, int UngradedStudentCount);

public sealed class GradeRemovalConfirmationRequiredException(GradeRemovalConfirmationResponse details)
    : ConfirmationRequiredException($"{details.GradedStudentCount} öğrencinin notu var, silinsin mi? Bu öğrenciler listeden çıkacak; onay verilmeden hiçbir değişiklik yapılmadı.", details)
{
    public GradeRemovalConfirmationResponse Details { get; } = details;
}

public interface IOpticalFileParser
{
    Task<OpticalParseResult> ParseAsync(Stream content, OpticalFormConfigurationInput configuration, CancellationToken cancellationToken);
}

public interface IClassListParser
{
    Task<ClassListParseResult> ParseAsync(Stream content, CancellationToken cancellationToken);
}

public interface IStudentDataImportService
{
    Task<ImportPreviewResponse> ImportAsync(Guid examId, Stream opticalFile, string opticalFileName, IReadOnlyCollection<ClassListFileInput> classListFiles, CancellationToken cancellationToken, bool confirmGradeRemoval = false);
    Task<ImportPreviewResponse> ImportClassListAsync(Guid examId, IReadOnlyCollection<ClassListFileInput> classListFiles, CancellationToken cancellationToken, bool confirmGradeRemoval = false);
    Task<bool?> RemoveAsync(Guid examId, string fileType, string? fileName, CancellationToken cancellationToken, bool confirmGradeRemoval = false);
    Task<ImportPreviewResponse?> GetPreviewAsync(Guid examId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<ImportIssue>?> GetIssuesAsync(Guid examId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<OpticalRecordResponse>?> GetOpticalRecordsAsync(Guid examId, CancellationToken cancellationToken);
}
