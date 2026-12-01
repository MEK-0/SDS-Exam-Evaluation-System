// Yetkili işlemlerin denetim kaydını tanımlar.
namespace SDS.Domain.Entities;

public sealed class AuditEntry
{
    public Guid Id { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public Guid? TargetId { get; set; }
    public Guid? FacultyId { get; set; }
    public Guid? CourseId { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public User? ActorUser { get; set; }
}
