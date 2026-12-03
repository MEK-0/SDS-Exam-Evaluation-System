// Bologna kaynaklarının ortak ara modelini, API modellerini ve servis sözleşmelerini tanımlar.
using SDS.Application.Coordinators;
using SDS.Domain.Entities;

namespace SDS.Application.Bologna;

public sealed record BolognaOutcome(string Code, string Description);

public sealed record BolognaCourse(
    string Code,
    string Name,
    int? Semester,
    TermSeason? Season,
    decimal? Ects,
    decimal? Credit,
    CatalogCourseType? Type,
    string? CoordinatorUsername,
    string? CoordinatorName,
    string? BolognaDetailId,
    IReadOnlyList<BolognaOutcome> Outcomes);

public sealed record BolognaCatalog(DateTime RetrievedAt, string? ProgramId, string? DepartmentName, IReadOnlyList<BolognaCourse> Courses);

public interface IBolognaSource
{
    LearningOutcomeSource Kind { get; }
    Task<BolognaCatalog> ReadAsync(CancellationToken cancellationToken);
}

public interface ILiveBolognaSource : IBolognaSource;

public sealed class BolognaOptions
{
    public string BaseUrl { get; set; } = "https://bologna.selcuk.edu.tr";
    public string ProgramId { get; set; } = "teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans";
    public string DepartmentName { get; set; } = "Bilgisayar Mühendisliği";
    public string? SnapshotPath { get; set; }
    public int DelayMilliseconds { get; set; } = 1000;
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class ImportValidationException(IReadOnlyList<string> errors)
    : ArgumentException($"Dosya okunamadı ({errors.Count} hata). {errors[0]}")
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public sealed class BolognaUnavailableException(string message) : InvalidOperationException(message);

public enum BolognaChangeKind
{
    New,
    Changed,
    Removed
}

public enum OutcomeChangeKind
{
    Added,
    Changed,
    Removed
}

public sealed record BolognaFieldChange(string Field, string? OldValue, string? NewValue);

public sealed record BolognaOutcomeChange(OutcomeChangeKind Kind, string? OldCode, string? OldDescription, string? NewCode, string? NewDescription);

public sealed record BolognaCourseDiff(
    string Code,
    string Name,
    BolognaChangeKind Kind,
    IReadOnlyList<BolognaFieldChange> FieldChanges,
    IReadOnlyList<BolognaOutcomeChange> OutcomeChanges,
    bool CoordinatorChanged,
    IReadOnlyList<string> Warnings);

public sealed record BolognaPreviewResponse(
    Guid PreviewId,
    Guid DepartmentId,
    LearningOutcomeSource Source,
    DateTime RetrievedAt,
    string? FallbackReason,
    int TotalCourses,
    int UnchangedCount,
    IReadOnlyList<BolognaCourseDiff> Courses,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<MissingCoordinatorResponse> MissingCoordinators);

public sealed class ApplyBolognaRequest
{
    public Guid PreviewId { get; set; }
    public List<string> CourseCodes { get; set; } = [];
}

public sealed record ApplyBolognaResponse(int NewCourses, int UpdatedCourses, int DeactivatedCourses, int NewOutcomeVersions);

public interface IBolognaImportService
{
    Task<BolognaPreviewResponse> PreviewFromBolognaAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<BolognaPreviewResponse> PreviewFromFileAsync(Guid departmentId, Stream content, string fileName, CancellationToken cancellationToken);
    Task<ApplyBolognaResponse> ApplyAsync(Guid departmentId, ApplyBolognaRequest request, CancellationToken cancellationToken);
    byte[] CreateTemplate();
}
