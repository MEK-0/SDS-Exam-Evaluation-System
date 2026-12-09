// Bölüm başkanının bölümündeki derslerin dönem değerlendirmesini tek listede görmesi ve indirmesi için model ve arayüz tanımlar.
namespace SDS.Application.Reports;

public sealed record CourseEvaluationLine(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    IReadOnlyList<string> Instructors,
    int CompletedExamCount,
    bool TermEvaluationAvailable,
    bool IsFrozen,
    decimal? WeightedAverage,
    decimal? SuccessRate,
    string Status);

public sealed record DepartmentEvaluationResponse(
    Guid DepartmentId,
    string DepartmentName,
    Guid TermId,
    string TermName,
    IReadOnlyList<CourseEvaluationLine> Courses);

public interface IDepartmentEvaluationService
{
    Task<DepartmentEvaluationResponse?> GetAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportCoursePdfAsync(Guid departmentId, Guid termId, Guid courseId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportZipAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken);
}
