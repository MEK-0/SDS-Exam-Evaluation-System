// Ders personeli (sorumlu veya yardımcı) ilişkisini tanımlar.
namespace SDS.Domain.Entities;

public sealed class CourseStaff
{
    public Guid CourseId { get; set; }
    public Guid UserId { get; set; }
    public CourseStaffKind Kind { get; set; }
    public Guid? AssignedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public Course Course { get; set; } = null!;
    public User User { get; set; } = null!;
    public User? AssignedByUser { get; set; }
}

public enum CourseStaffKind
{
    Responsible,
    Assistant
}
