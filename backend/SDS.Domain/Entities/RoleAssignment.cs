// Kullanıcıya fakülte veya bölüm kapsamlı yönetim rolü atamasını tanımlar.
namespace SDS.Domain.Entities;

public sealed class RoleAssignment
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ManagementRole Role { get; set; }
    public Guid? FacultyId { get; set; }
    public Guid? DepartmentId { get; set; }
    public User User { get; set; } = null!;
    public Faculty? Faculty { get; set; }
    public Department? Department { get; set; }
}

public enum ManagementRole
{
    Dean,
    DepartmentHead,
    SystemAdmin
}
