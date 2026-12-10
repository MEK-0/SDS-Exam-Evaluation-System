// Öğrenci, ders öğrenme çıktısı ve örnek kâğıt raporlarının API modellerini ve servis sözleşmesini tanımlar.
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;

namespace SDS.Application.Reports;

public sealed record ReportStudentOption(string StudentNumber, string StudentName);

public sealed record StudentReportResponse(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    string TermName,
    string StudentNumber,
    string StudentName,
    IReadOnlyList<StudentExamLine> Exams,
    TermStudentResponse? Term,
    IReadOnlyList<StudentComponentLine> Components,
    string? TermMessage,
    bool IsFrozen,
    string? FreezeNotice,
    decimal OutcomeSuccessThreshold,
    IReadOnlyList<StudentOutcomeLine> Outcomes);

public sealed record StudentExamLine(Guid ExamId, ExamType ExamType, string ExamTypeName, DateOnly? ExamDate, string Status, decimal? Score);

public sealed record StudentComponentLine(ExamType Component, string ComponentName, decimal Weight, decimal? Score);

public sealed record StudentOutcomeLine(Guid OutcomeId, string Code, int VersionNo, string Description, decimal? SuccessRate, decimal EarnedPoints, decimal DistributedPoints, string Status);

public sealed record CourseOutcomeReportResponse(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    string TermName,
    decimal OutcomeSuccessThreshold,
    IReadOnlyList<CourseOutcomeLine> Outcomes,
    string? Notice);

public sealed record CourseOutcomeLine(
    Guid OutcomeId,
    string Code,
    int VersionNo,
    string Description,
    decimal? SuccessRate,
    decimal EarnedPoints,
    decimal DistributedPoints,
    string Status,
    IReadOnlyList<OutcomeMeasuringQuestion> Questions);

public sealed record OutcomeMeasuringQuestion(Guid ExamId, ExamType ExamType, string ExamTypeName, int QuestionNumber, decimal Points, decimal SharePercent, bool IsExcluded, decimal? SuccessRate);

public sealed record SamplePapersResponse(
    Guid ExamId,
    Guid CourseId,
    string CourseCode,
    string CourseName,
    ExamType ExamType,
    string ExamTypeName,
    DateOnly? ExamDate,
    IReadOnlyList<SamplePaper> Papers,
    string? Message,
    int PerGroup = SamplePaperSelector.DefaultPerGroup,
    string? Warning = null);

public sealed record SamplePaper(string Level, string StudentNumber, string StudentName, string? BookletCode, decimal Score, IReadOnlyList<SampleAnswer> Answers, decimal? RawScore = null);

public sealed record SampleAnswer(int QuestionNumber, string? StudentAnswer, string? CorrectAnswer, decimal? Points, decimal? MaximumPoints, string? Note, int DisplayNumber = 0, bool IsCorrect = false, bool IsBlank = false, bool IsCancelled = false);

public interface ICourseReportService
{
    Task<IReadOnlyList<ReportStudentOption>?> GetStudentsAsync(Guid courseId, CancellationToken cancellationToken);

    Task<StudentReportResponse?> GetStudentAsync(Guid courseId, string studentNumber, CancellationToken cancellationToken);

    Task<ReportFile?> ExportStudentAsync(Guid courseId, string studentNumber, ReportFormat format, bool anonymous, CancellationToken cancellationToken);

    Task<CourseOutcomeReportResponse?> GetOutcomesAsync(Guid courseId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportOutcomesAsync(Guid courseId, ReportFormat format, CancellationToken cancellationToken);

    Task<SamplePapersResponse?> GetSamplePapersAsync(Guid examId, int perGroup, CancellationToken cancellationToken);

    Task<ReportFile?> ExportSamplePapersAsync(Guid examId, ReportFormat format, bool anonymous, int perGroup, CancellationToken cancellationToken);

    Task<ReportFile?> ExportSampleOpticalFormsAsync(Guid examId, bool anonymous, int perGroup, CancellationToken cancellationToken);
}
