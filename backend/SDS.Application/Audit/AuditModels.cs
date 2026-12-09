// Denetim kaydı listeleme ve geri alma işlemlerinin API modellerini ve servis sözleşmelerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.Reports;

namespace SDS.Application.Audit;

public sealed class AuditEntryQuery
{
    [Range(1, 100000)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 25;

    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    [MaxLength(64)]
    public string? Action { get; set; }

    public Guid? ActorUserId { get; set; }

    [MaxLength(64)]
    public string? TargetType { get; set; }

    public Guid? CourseId { get; set; }
}

public sealed class UndoAuditEntryRequest
{
    [Required(ErrorMessage = "Geri alma için gerekçe girilmelidir.")]
    [MaxLength(1000)]
    public string Reason { get; set; } = string.Empty;
}

public sealed record AuditEntryResponse(
    Guid Id,
    DateTime CreatedAt,
    Guid? ActorUserId,
    string? ActorName,
    string Action,
    string TargetType,
    Guid? TargetId,
    Guid? CourseId,
    string? CourseCode,
    string? CourseName,
    string? OldValue,
    string? NewValue,
    string? Reason,
    Guid? ReversesEntryId,
    Guid? ReversedByEntryId,
    bool CanUndo);

public sealed record AuditEntryPageResponse(IReadOnlyCollection<AuditEntryResponse> Items, int Page, int PageSize, int TotalCount);

public static class AuditExportLimits
{
    public const int MaxRows = 5000;
}

public sealed record AuditExportRow(
    DateTime CreatedAt,
    string? ActorName,
    string Action,
    string TargetType,
    string? CourseCode,
    string? CourseName,
    string? OldValue,
    string? NewValue,
    string? Reason);

public sealed record AuditExportInput(
    IReadOnlyList<AuditExportRow> Rows,
    int TotalCount,
    string FilterSummary,
    string GeneratedBy,
    DateTime GeneratedAtUtc);

public interface IAuditQueryService
{
    Task<ReportFile> ExportAsync(AuditEntryQuery query, ReportFormat format, CancellationToken cancellationToken);
    Task<AuditEntryPageResponse> GetAsync(AuditEntryQuery query, CancellationToken cancellationToken);
    Task<AuditEntryResponse?> UndoAsync(Guid entryId, UndoAuditEntryRequest request, CancellationToken cancellationToken);
}
