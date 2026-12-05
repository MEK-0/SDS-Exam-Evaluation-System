// Aynı katalog dersinin dönemlerini karşılaştıran yanıt modellerini ve servis sözleşmesini tanımlar.
using SDS.Application.Reports;
using SDS.Domain.Entities;

namespace SDS.Application.TermComparison;

public sealed record TermComparisonResponse(
    Guid CatalogCourseId,
    string CourseCode,
    string CourseName,
    string DepartmentName,
    IReadOnlyList<TermComparisonRow> Terms,
    IReadOnlyList<ComparisonOutcome> Outcomes,
    bool HasMultipleOutcomeVersions,
    IReadOnlyList<OutcomeDefinitionChange> DefinitionChanges,
    bool CanCompare,
    string? Message);

public sealed record TermComparisonRow(
    Guid CourseId,
    Guid TermId,
    string AcademicYear,
    TermSeason Season,
    string TermName,
    TermStatus Status,
    bool HasData,
    int? ParticipatingStudents,
    decimal? Average,
    decimal? PassRate,
    bool IsFrozen,
    int? MethodVersion,
    string? Note,
    IReadOnlyList<int> OutcomeVersionNos,
    bool OutcomeVersionChanged,
    IReadOnlyList<TermOutcomeValue> Outcomes);

public sealed record TermOutcomeValue(Guid OutcomeId, decimal? SuccessRate, decimal EarnedPoints, decimal DistributedPoints);

public sealed record ComparisonOutcome(Guid OutcomeId, string Code, int VersionNo, string Description, int DisplayOrder);

public sealed record OutcomeDefinitionChange(string Code, IReadOnlyList<OutcomeDefinitionVersion> Versions);

public sealed record OutcomeDefinitionVersion(int VersionNo, string? Description);

public interface ITermComparisonService
{
    Task<TermComparisonResponse?> GetAsync(Guid catalogCourseId, CancellationToken cancellationToken);

    Task<ReportFile?> ExportAsync(Guid catalogCourseId, ReportFormat format, CancellationToken cancellationToken);
}
