// Katalog dersi ve dönemlik dersin öğrenme çıktısı sürümü API modellerini tanımlar.
using SDS.Domain.Entities;

namespace SDS.Application.Catalog;

public sealed record CatalogCourseResponse(
    Guid Id,
    Guid DepartmentId,
    string Code,
    string Name,
    int? Semester,
    TermSeason? Season,
    decimal? Ects,
    decimal? Credit,
    CatalogCourseType? Type,
    Guid? CoordinatorUserId,
    string? CoordinatorUsername,
    string? CoordinatorName,
    bool IsActive,
    Guid? CurrentVersionId,
    int? CurrentVersionNo,
    int OutcomeCount);

public sealed record CatalogOutcomeResponse(Guid Id, string Code, string Description, int DisplayOrder);

public sealed record OutcomeSetVersionResponse(Guid Id, int VersionNo, LearningOutcomeSource Source, DateTime CreatedAt, IReadOnlyCollection<CatalogOutcomeResponse> Outcomes);

public sealed record CatalogCourseDetailResponse(CatalogCourseResponse Course, OutcomeSetVersionResponse? CurrentVersion, int VersionCount);

public sealed record CourseOutcomeSetResponse(
    Guid CourseId,
    Guid CatalogCourseId,
    OutcomeSetVersionResponse? BoundVersion,
    OutcomeSetVersionResponse? CurrentVersion,
    bool CanChange,
    string? BlockedReason,
    int DraftMappingCount);

public sealed class ChangeOutcomeSetRequest
{
    public Guid VersionId { get; set; }
    public bool Confirm { get; set; }
}

public sealed record AffectedExamResponse(Guid ExamId, ExamType ExamType, int RemovedMappingCount);

public sealed record ChangeOutcomeSetResponse(CourseOutcomeSetResponse OutcomeSet, int RemovedMappingCount, IReadOnlyCollection<AffectedExamResponse> AffectedExams);

public interface ICatalogService
{
    Task<IReadOnlyCollection<CatalogCourseResponse>?> GetDepartmentCoursesAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<CatalogCourseDetailResponse?> GetCourseAsync(Guid catalogCourseId, CancellationToken cancellationToken);
    Task<CourseOutcomeSetResponse?> GetOutcomeSetAsync(Guid courseId, CancellationToken cancellationToken);
    Task<ChangeOutcomeSetResponse?> ChangeOutcomeSetAsync(Guid courseId, ChangeOutcomeSetRequest request, CancellationToken cancellationToken);
}
