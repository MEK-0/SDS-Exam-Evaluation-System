// Bölüm ve fakülte raporlarının API modellerini, toplam hesabını ve servis sözleşmesini tanımlar.
using SDS.Application.Analysis;
using SDS.Domain.Entities;

namespace SDS.Application.Reports;

public sealed record CourseSummaryLine(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    int StudentCount,
    int? ParticipatingStudents,
    decimal? Average,
    int? PassedCount,
    decimal? PassRate,
    bool IsComplete,
    string CompletionStatus,
    bool IsFrozen,
    string? Note);

public sealed record ReportTotals(
    int CourseCount,
    int CompletedCourseCount,
    int StudentCount,
    int ParticipatingStudents,
    decimal? Average,
    int PassedCount,
    decimal? PassRate);

public sealed record DepartmentReportResponse(
    Guid DepartmentId,
    string DepartmentName,
    string FacultyName,
    Guid TermId,
    string TermName,
    TermStatus TermStatus,
    IReadOnlyList<CourseSummaryLine> Courses,
    ReportTotals Totals,
    int SubmittedCourseCount = 0,
    int TotalCourseCount = 0);

public sealed record DepartmentSummaryLine(Guid DepartmentId, string DepartmentName, ReportTotals Totals);

public sealed record FacultyReportResponse(
    Guid FacultyId,
    string FacultyName,
    Guid TermId,
    string TermName,
    TermStatus TermStatus,
    IReadOnlyList<DepartmentSummaryLine> Departments,
    ReportTotals Totals,
    int SubmittedCourseCount = 0,
    int TotalCourseCount = 0);

public sealed record CourseSummarySource(CourseSummaryLine Line, IReadOnlyList<decimal> Scores);

public static class ManagementReportCalculator
{
    public static ReportTotals Totals(IReadOnlyCollection<CourseSummarySource> courses)
    {
        var scores = courses.SelectMany(item => item.Scores).ToList();
        var passed = courses.Sum(item => item.Line.PassedCount ?? 0);
        return new ReportTotals(
            courses.Count,
            courses.Count(item => item.Line.IsComplete),
            courses.Sum(item => item.Line.StudentCount),
            scores.Count,
            scores.Count == 0 ? null : AnalysisRounding.Round(scores.Average()),
            passed,
            scores.Count == 0 ? null : AnalysisRounding.Percentage(passed, scores.Count));
    }
}

public interface IManagementReportService
{
    Task<DepartmentReportResponse?> GetDepartmentAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportDepartmentAsync(Guid departmentId, Guid termId, ReportFormat format, CancellationToken cancellationToken);

    Task<FacultyReportResponse?> GetFacultyAsync(Guid facultyId, Guid termId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportFacultyAsync(Guid facultyId, Guid termId, ReportFormat format, CancellationToken cancellationToken);
}
