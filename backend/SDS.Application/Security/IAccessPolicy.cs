// Ders, bölüm, fakülte ve kullanıcı erişim kararlarını tek noktada tanımlar.
namespace SDS.Application.Security;

public interface IAccessPolicy
{
    Task<bool> CanReadCourseAsync(Guid courseId, CancellationToken cancellationToken);

    Task<bool> CanEditCourseAsync(Guid courseId, CancellationToken cancellationToken);

    Task<bool> CanManageCourseStaffAsync(Guid courseId, CancellationToken cancellationToken);

    Task<bool> CanCreateCourseAsync(Guid departmentId, CancellationToken cancellationToken);

    Task<bool> CanManageDepartmentAsync(Guid departmentId, CancellationToken cancellationToken);

    Task<bool> CanManageFacultyAsync(Guid facultyId, CancellationToken cancellationToken);

    Task<bool> CanManageUserAsync(Guid targetUserId, CancellationToken cancellationToken);

    Task<bool> CanManageCourseResponsiblesAsync(Guid courseId, CancellationToken cancellationToken);

    Task<bool> CanAddUserToDepartmentAsync(Guid departmentId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, CoursePermissions>> GetCoursePermissionsAsync(IReadOnlyCollection<Guid> courseIds, CancellationToken cancellationToken);

    Task<bool> IsSystemAdminAsync(CancellationToken cancellationToken);

    Task<bool> HasDeanScopeAsync(CancellationToken cancellationToken);

    Task<bool> HasManagementScopeAsync(CancellationToken cancellationToken);

    Task<ManagementScope> GetManagementScopeAsync(CancellationToken cancellationToken);

    Task<IReadOnlyCollection<Guid>> GetManageableUserIdsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyCollection<Guid>?> GetReadableCourseIdsAsync(CancellationToken cancellationToken);

    Task<bool> CanReadCatalogCourseAsync(Guid catalogCourseId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<Guid>> GetReadableCatalogCourseIdsAsync(CancellationToken cancellationToken);
}

public sealed record CoursePermissions(bool CanEdit, bool CanManageStaff, bool CanManageResponsibles)
{
    public static readonly CoursePermissions None = new(false, false, false);
}

public sealed record ManagementScope(IReadOnlyCollection<Guid> DeanFacultyIds, IReadOnlyCollection<Guid> HeadDepartmentIds);
