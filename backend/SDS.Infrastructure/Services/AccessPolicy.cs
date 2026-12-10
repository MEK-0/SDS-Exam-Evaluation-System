// Erişim kararlarını her istekte veritabanındaki rol atamaları ve ders personeli kayıtlarından verir.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class AccessPolicy(SdsDbContext dbContext, ICurrentUser currentUser) : IAccessPolicy
{
    public async Task<bool> CanReadCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var scope = await GetCourseScopeAsync(courseId, cancellationToken);
        if (scope is null) return false;
        if (await IsStaffAsync(userId.Value, courseId, cancellationToken)) return true;
        return await HasManagementOverAsync(userId.Value, scope.DepartmentId, scope.FacultyId, cancellationToken);
    }

    public async Task<bool> CanEditCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        if (await GetCourseScopeAsync(courseId, cancellationToken) is null) return false;
        return await IsStaffAsync(userId.Value, courseId, cancellationToken);
    }

    public async Task<bool> CanManageCourseStaffAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        if (await GetCourseScopeAsync(courseId, cancellationToken) is null) return false;
        var isResponsible = await dbContext.CourseStaff
            .AsNoTracking()
            .AnyAsync(item => item.CourseId == courseId && item.UserId == userId.Value && item.Kind == CourseStaffKind.Responsible, cancellationToken);
        return isResponsible;
    }

    public async Task<bool> CanCreateCourseAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        return await IsHeadOfAsync(userId.Value, departmentId, cancellationToken);
    }

    public async Task<bool> CanManageDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var facultyId = await GetFacultyIdAsync(departmentId, cancellationToken);
        if (facultyId is null) return false;
        return await IsDeanOfAsync(userId.Value, facultyId.Value, cancellationToken);
    }

    public async Task<bool> CanManageFacultyAsync(Guid facultyId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        return await IsDeanOfAsync(userId.Value, facultyId, cancellationToken);
    }

    public async Task<bool> CanManageUserAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var scope = await GetManagementScopeAsync(cancellationToken);
        var candidates = await LoadManageCandidatesAsync(targetUserId, cancellationToken);
        var target = candidates.SingleOrDefault();
        return target is not null && IsManageable(target, scope.DeanFacultyIds.ToList(), scope.HeadDepartmentIds.ToList());
    }

    public async Task<bool> CanManageCourseResponsiblesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var scope = await GetCourseScopeAsync(courseId, cancellationToken);
        if (scope is null) return false;
        return await IsHeadOfAsync(userId.Value, scope.DepartmentId, cancellationToken);
    }

    public async Task<bool> CanAddUserToDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var facultyId = await GetFacultyIdAsync(departmentId, cancellationToken);
        if (facultyId is null) return false;
        return await HasManagementOverAsync(userId.Value, departmentId, facultyId.Value, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, CoursePermissions>> GetCoursePermissionsAsync(IReadOnlyCollection<Guid> courseIds, CancellationToken cancellationToken)
    {
        var result = courseIds.Distinct().ToDictionary(id => id, _ => CoursePermissions.None);
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null || result.Count == 0) return result;
        var ids = result.Keys.ToList();
        var staff = await dbContext.CourseStaff
            .AsNoTracking()
            .Where(item => item.UserId == userId.Value && ids.Contains(item.CourseId))
            .Select(item => new { item.CourseId, item.Kind })
            .ToListAsync(cancellationToken);
        var headDepartments = (await GetManagementScopeAsync(cancellationToken)).HeadDepartmentIds.ToList();
        var departments = await dbContext.Courses
            .AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.DepartmentId })
            .ToListAsync(cancellationToken);
        foreach (var course in departments)
        {
            var row = staff.FirstOrDefault(item => item.CourseId == course.Id);
            result[course.Id] = new CoursePermissions(
                row is not null,
                row?.Kind == CourseStaffKind.Responsible,
                headDepartments.Contains(course.DepartmentId));
        }

        return result;
    }

    public async Task<bool> IsSystemAdminAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        return await dbContext.RoleAssignments.AsNoTracking().AnyAsync(item => item.UserId == userId.Value && item.Role == ManagementRole.SystemAdmin, cancellationToken);
    }

    public async Task<bool> HasDeanScopeAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        var facultyIds = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.UserId == userId.Value && item.Role == ManagementRole.Dean && item.FacultyId != null)
            .Select(item => item.FacultyId!.Value)
            .ToListAsync(cancellationToken);
        foreach (var facultyId in facultyIds)
        {
            if (await CanManageFacultyAsync(facultyId, cancellationToken)) return true;
        }

        return false;
    }

    public async Task<ManagementScope> GetManagementScopeAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return new ManagementScope([], []);
        var assignments = await LoadAssignmentsAsync(userId.Value, cancellationToken);
        var faculties = assignments.Where(item => item.Role == ManagementRole.Dean && item.FacultyId.HasValue).Select(item => item.FacultyId!.Value).Distinct().ToList();
        var departments = assignments.Where(item => item.Role == ManagementRole.DepartmentHead && item.DepartmentId.HasValue).Select(item => item.DepartmentId!.Value).Distinct().ToList();
        return new ManagementScope(faculties, departments);
    }

    public async Task<IReadOnlyCollection<Guid>> GetManageableUserIdsAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return [];
        var scope = await GetManagementScopeAsync(cancellationToken);
        var faculties = scope.DeanFacultyIds.ToList();
        var departments = scope.HeadDepartmentIds.ToList();
        var candidates = await LoadManageCandidatesAsync(null, cancellationToken);
        return candidates.Where(candidate => IsManageable(candidate, faculties, departments)).Select(candidate => candidate.Id).ToList();
    }

    public async Task<bool> HasManagementScopeAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return false;
        return await dbContext.RoleAssignments.AsNoTracking().AnyAsync(item => item.UserId == userId.Value && item.Role != ManagementRole.SystemAdmin, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>?> GetReadableCourseIdsAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return null;
        var assignments = await LoadAssignmentsAsync(userId.Value, cancellationToken);
        var deanFaculties = assignments.Where(item => item.Role == ManagementRole.Dean && item.FacultyId.HasValue).Select(item => item.FacultyId!.Value).ToList();
        var headDepartments = assignments.Where(item => item.Role == ManagementRole.DepartmentHead && item.DepartmentId.HasValue).Select(item => item.DepartmentId!.Value).ToList();
        return await dbContext.Courses
            .AsNoTracking()
            .Where(item => item.Staff.Any(staff => staff.UserId == userId.Value)
                || deanFaculties.Contains(item.Department.FacultyId)
                || headDepartments.Contains(item.DepartmentId))
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> CanReadCatalogCourseAsync(Guid catalogCourseId, CancellationToken cancellationToken)
    {
        var readable = await GetReadableCatalogCourseIdsAsync(cancellationToken);
        return readable.Contains(catalogCourseId);
    }

    public async Task<IReadOnlyCollection<Guid>> GetReadableCatalogCourseIdsAsync(CancellationToken cancellationToken)
    {
        var userId = await GetActiveUserIdAsync(cancellationToken);
        if (userId is null) return [];
        var scope = await GetManagementScopeAsync(cancellationToken);
        var deanFaculties = scope.DeanFacultyIds.ToList();
        var headDepartments = scope.HeadDepartmentIds.ToList();
        return await dbContext.CatalogCourses
            .AsNoTracking()
            .Where(item => item.Courses.Any(course => course.Staff.Any(staff => staff.UserId == userId.Value))
                || deanFaculties.Contains(item.Department.FacultyId)
                || headDepartments.Contains(item.DepartmentId))
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
    }

    private async Task<Guid?> GetActiveUserIdAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return null;
        var isActive = await dbContext.Users.AsNoTracking().AnyAsync(item => item.Id == userId.Value && item.IsActive, cancellationToken);
        return isActive ? userId : null;
    }

    private async Task<List<ManageCandidate>> LoadManageCandidatesAsync(Guid? onlyUserId, CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .AsNoTracking()
            .Where(item => onlyUserId == null || item.Id == onlyUserId)
            .Select(item => new ManageCandidate(
                item.Id,
                item.DepartmentId,
                item.Department == null ? (Guid?)null : item.Department.FacultyId,
                item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.Dean),
                item.RoleAssignments.Any(),
                item.RoleAssignments
                    .Select(assignment => assignment.FacultyId ?? (assignment.Department == null ? (Guid?)null : assignment.Department.FacultyId))
                    .ToList()))
            .ToListAsync(cancellationToken);
    }

    private static bool IsManageable(ManageCandidate target, List<Guid> deanFaculties, List<Guid> headDepartments)
    {
        var deanOverAssignment = target.AssignmentFaculties.Any(facultyId => facultyId.HasValue && deanFaculties.Contains(facultyId.Value));
        if (target.IsDean)
        {
            if (!deanOverAssignment) return false;
            if (!target.DepartmentId.HasValue || !target.DepartmentFacultyId.HasValue) return true;
            return deanFaculties.Contains(target.DepartmentFacultyId.Value) || headDepartments.Contains(target.DepartmentId.Value);
        }

        if (target.HasAssignment) return deanOverAssignment;
        if (!target.DepartmentId.HasValue || !target.DepartmentFacultyId.HasValue) return false;
        return headDepartments.Contains(target.DepartmentId.Value) || deanFaculties.Contains(target.DepartmentFacultyId.Value);
    }

    private async Task<CourseScope?> GetCourseScopeAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return await dbContext.Courses
            .AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new CourseScope(item.DepartmentId, item.Department.FacultyId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<Guid?> GetFacultyIdAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        return await dbContext.Departments
            .AsNoTracking()
            .Where(item => item.Id == departmentId)
            .Select(item => (Guid?)item.FacultyId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> IsStaffAsync(Guid userId, Guid courseId, CancellationToken cancellationToken)
    {
        return await dbContext.CourseStaff.AsNoTracking().AnyAsync(item => item.CourseId == courseId && item.UserId == userId, cancellationToken);
    }

    private async Task<bool> IsHeadOfAsync(Guid userId, Guid departmentId, CancellationToken cancellationToken)
    {
        return await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(item => item.UserId == userId && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId, cancellationToken);
    }

    private async Task<bool> IsDeanOfAsync(Guid userId, Guid facultyId, CancellationToken cancellationToken)
    {
        return await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(item => item.UserId == userId && item.Role == ManagementRole.Dean && item.FacultyId == facultyId, cancellationToken);
    }

    private async Task<bool> HasManagementOverAsync(Guid userId, Guid departmentId, Guid facultyId, CancellationToken cancellationToken)
    {
        return await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(
                item => item.UserId == userId
                    && (item.Role == ManagementRole.Dean && item.FacultyId == facultyId
                        || item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId),
                cancellationToken);
    }

    private async Task<List<RoleAssignment>> LoadAssignmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.RoleAssignments.AsNoTracking().Where(item => item.UserId == userId).ToListAsync(cancellationToken);
    }

    private sealed record ManageCandidate(Guid Id, Guid? DepartmentId, Guid? DepartmentFacultyId, bool IsDean, bool HasAssignment, List<Guid?> AssignmentFaculties);

    private sealed record CourseScope(Guid DepartmentId, Guid FacultyId);
}
