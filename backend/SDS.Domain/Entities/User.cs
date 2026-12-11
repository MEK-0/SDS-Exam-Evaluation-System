// SDS kullanıcı varlığını tanımlar.
namespace SDS.Domain.Entities;

public sealed class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PersonnelNumber { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public bool MustChangePassword { get; set; }
    public bool IsActive { get; set; } = true;
    public bool TourDisabled { get; set; }
    public List<string> CompletedTours { get; set; } = new();
    public AuthSource AuthSource { get; set; } = AuthSource.Local;
    public string? ExternalSubject { get; set; }
    public DateTime CreatedAt { get; set; }
    public Department? Department { get; set; }
    public ICollection<RoleAssignment> RoleAssignments { get; set; } = new List<RoleAssignment>();
    public ICollection<CourseStaff> CourseStaffAssignments { get; set; } = new List<CourseStaff>();
}

public enum UserRole
{
    Admin,
    AdminInstructor,
    Instructor
}

public enum AuthSource
{
    Local
}
