// Organizasyon yönetimi uygulama servisi sözleşmesini tanımlar.
namespace SDS.Application.Organization;

public interface IOrganizationService
{
    Task<OrganizationResponse> GetOrganizationAsync(CancellationToken cancellationToken);
    Task<AcademicYearNode> CreateAcademicYearAsync(CreateAcademicYearRequest request, CancellationToken cancellationToken);
    Task<TermNode?> CreateTermAsync(CreateTermRequest request, CancellationToken cancellationToken);
    Task<TermClosePreviewResponse?> GetClosePreviewAsync(Guid termId, CancellationToken cancellationToken);
    Task<TermNode?> ChangeTermStatusAsync(Guid termId, ChangeTermStatusRequest request, CancellationToken cancellationToken);
    Task<DepartmentNode?> CreateDepartmentAsync(Guid facultyId, SaveDepartmentRequest request, CancellationToken cancellationToken);
    Task<DepartmentNode?> RenameDepartmentAsync(Guid departmentId, SaveDepartmentRequest request, CancellationToken cancellationToken);
    Task<RoleAssignmentResponse?> AssignDepartmentHeadAsync(Guid departmentId, AssignRoleRequest request, CancellationToken cancellationToken);
    Task<bool> RemoveDepartmentHeadAsync(Guid departmentId, Guid userId, CancellationToken cancellationToken);
    Task<RoleAssignmentResponse?> GrantDeanAsync(Guid facultyId, AssignRoleRequest request, CancellationToken cancellationToken);
    Task<bool> RevokeDeanAsync(Guid facultyId, Guid userId, CancellationToken cancellationToken);
}
