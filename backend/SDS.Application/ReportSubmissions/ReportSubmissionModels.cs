// Ders değerlendirme raporunun bölüm başkanlığına gönderimi için istek/yanıt modelleri ve servis arayüzünü tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.ReportSubmissions;

public static class ReportSubmissionMessages
{
    public const string NotSubmitted = "Rapor henüz bölüm başkanlığına gönderilmedi.";
    public const string Locked = "Rapor bölüm başkanlığına gönderildi. Değişiklik için raporu geri çekin veya revizyon bekleyin.";
}

public sealed class RequestReportRevisionRequest
{
    [Required, MaxLength(2000)] public string Note { get; set; } = string.Empty;
}

public sealed record ReportTransitionResponse(
    ReportSubmissionStatus From,
    ReportSubmissionStatus To,
    string ActorName,
    DateTime CreatedAt,
    string? Note);

public sealed record ReportSubmissionResponse(
    Guid CourseId,
    ReportSubmissionStatus Status,
    DateTime? SubmittedAt,
    string? SubmittedByName,
    string? RevisionNote,
    bool CanSubmit,
    bool CanWithdraw,
    bool CanReview,
    IReadOnlyList<string> IncludedReports,
    IReadOnlyList<ReportTransitionResponse> History);

public sealed record PendingReviewCountResponse(int Count);

public interface ICourseReportSubmissionService
{
    Task<ReportSubmissionResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken);

    Task<ReportSubmissionResponse?> SubmitAsync(Guid courseId, CancellationToken cancellationToken);

    Task<ReportSubmissionResponse?> WithdrawAsync(Guid courseId, CancellationToken cancellationToken);

    Task<ReportSubmissionResponse?> RequestRevisionAsync(Guid courseId, RequestReportRevisionRequest request, CancellationToken cancellationToken);

    Task<ReportSubmissionResponse?> AcceptAsync(Guid courseId, CancellationToken cancellationToken);

    Task<int> GetPendingReviewCountAsync(CancellationToken cancellationToken);
}
