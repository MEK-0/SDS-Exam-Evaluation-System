// Fakülte, bölüm, akademik yıl, dönem ve yönetim rolü yönetimi için istek ve yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.Organization;

public sealed class CreateAcademicYearRequest
{
    [Required, StringLength(32)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public sealed class CreateTermRequest
{
    [Required] public Guid AcademicYearId { get; set; }
    [Required] public TermSeason Season { get; set; }
}

public sealed class ChangeTermStatusRequest
{
    [Required] public TermStatus Status { get; set; }
}

public sealed class SaveDepartmentRequest
{
    [Required, StringLength(160, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
}

public sealed class AssignRoleRequest
{
    [Required] public Guid UserId { get; set; }
}

public sealed record TermNode(Guid Id, Guid AcademicYearId, string AcademicYear, TermSeason Season, TermStatus Status);
public sealed record AcademicYearNode(Guid Id, string Name, bool IsActive, IReadOnlyCollection<TermNode> Terms);
public sealed record OrganizationUserRef(Guid UserId, string DisplayName);
public sealed record DepartmentNode(Guid Id, Guid FacultyId, string Name, IReadOnlyCollection<OrganizationUserRef> Heads);
public sealed record FacultyNode(Guid Id, string Name, IReadOnlyCollection<OrganizationUserRef> Deans, IReadOnlyCollection<DepartmentNode> Departments, IReadOnlyCollection<AcademicYearNode> AcademicYears);
public sealed record OrganizationResponse(IReadOnlyCollection<FacultyNode> Faculties);
public sealed record RoleAssignmentResponse(Guid Id, Guid UserId, string DisplayName, ManagementRole Role, Guid? FacultyId, Guid? DepartmentId);
