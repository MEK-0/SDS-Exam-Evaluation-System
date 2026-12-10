// Dersin dönem raporunun bölüm başkanlığına gönderim durumunu ve durum geçişlerini tanımlar.
namespace SDS.Domain.Entities;

public enum ReportSubmissionStatus
{
    Draft,
    Submitted,
    RevisionRequested,
    Accepted
}

public sealed class CourseReportSubmission
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public ReportSubmissionStatus Status { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? SubmittedByUserId { get; set; }
    public string? RevisionNote { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Course Course { get; set; } = null!;
    public User? SubmittedByUser { get; set; }
}

public sealed class CourseReportTransition
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public ReportSubmissionStatus FromStatus { get; set; }
    public ReportSubmissionStatus ToStatus { get; set; }
    public Guid ActorUserId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public Course Course { get; set; } = null!;
    public User ActorUser { get; set; } = null!;
}
