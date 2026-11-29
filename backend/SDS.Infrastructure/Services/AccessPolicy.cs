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
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var scope = await GetCourseScopeAsync(courseId, cancellationToken);
        if (scope is null) return false;
        if (await IsStaffAsync(userId.Value, courseId, cancellationToken)) return true;
        return await HasManagementOverAsync(userId.Value, scope.DepartmentId, scope.FacultyId, cancellationToken);
    }

    public async Task<bool> CanEditCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        if (await GetCourseScopeAsync(courseId, cancellationToken) is null) return false;
        return await IsStaffAsync(userId.Value, courseId, cancellationToken);
    }

    public async Task<bool> CanManageCourseStaffAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var scope = await GetCourseScopeAsync(courseId, cancellationToken);
        if (scope is null) return false;
        var isResponsible = await dbContext.CourseStaff
            .AsNoTracking()
            .AnyAsync(item => item.CourseId == courseId && item.UserId == userId.Value && item.Kind == CourseStaffKind.Responsible, cancellationToken);
        if (isResponsible) return true;
        return await HasManagementOverAsync(userId.Value, scope.DepartmentId, scope.FacultyId, cancellationToken);
    }

    public async Task<bool> CanCreateCourseAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var facultyId = await GetFacultyIdAsync(departmentId, cancellationToken);
        if (facultyId is null) return false;
        return await HasManagementOverAsync(userId.Value, departmentId, facultyId.Value, cancellationToken);
    }

    public async Task<bool> CanManageDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var facultyId = await GetFacultyIdAsync(departmentId, cancellationToken);
        if (facultyId is null) return false;
        return await IsDeanOfAsync(userId.Value, facultyId.Value, cancellationToken);
    }

    public async Task<bool> CanManageFacultyAsync(Guid facultyId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        return await IsDeanOfAsync(userId.Value, facultyId, cancellationToken);
    }

    public async Task<bool> CanManageUserAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var target = await dbContext.Users
            .AsNoTracking()
            .Where(item => item.Id == targetUserId)
            .Select(item => new { item.DepartmentId, FacultyId = item.Department == null ? (Guid?)null : item.Department.FacultyId })
            .SingleOrDefaultAsync(cancellationToken);
        if (target is null) return false;
        if (target.DepartmentId.HasValue && target.FacultyId.HasValue)
        {
            if (!await HasManagementOverAsync(userId.Value, target.DepartmentId.Value, target.FacultyId.Value, cancellationToken)) return false;
            return await CanActOnDeanTargetAsync(userId.Value, targetUserId, cancellationToken);
        }

        return await SharesFacultyWithTargetAsync(userId.Value, targetUserId, cancellationToken);
    }

    public async Task<bool> CanManageCourseResponsiblesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var scope = await GetCourseScopeAsync(courseId, cancellationToken);
        if (scope is null) return false;
        return await HasManagementOverAsync(userId.Value, scope.DepartmentId, scope.FacultyId, cancellationToken);
    }

    public async Task<bool> CanAddUserToDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        var facultyId = await GetFacultyIdAsync(departmentId, cancellationToken);
        if (facultyId is null) return false;
        return await HasManagementOverAsync(userId.Value, departmentId, facultyId.Value, cancellationToken);
    }

    public async Task<bool> HasDeanScopeAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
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
        var userId = currentUser.Get().Id;
        if (userId is null) return new ManagementScope([], []);
        var assignments = await LoadAssignmentsAsync(userId.Value, cancellationToken);
        var faculties = assignments.Where(item => item.Role == ManagementRole.Dean && item.FacultyId.HasValue).Select(item => item.FacultyId!.Value).Distinct().ToList();
        var departments = assignments.Where(item => item.Role == ManagementRole.DepartmentHead && item.DepartmentId.HasValue).Select(item => item.DepartmentId!.Value).Distinct().ToList();
        return new ManagementScope(faculties, departments);
    }

    public async Task<IReadOnlyCollection<Guid>> GetManageableUserIdsAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return [];
        var scope = await GetManagementScopeAsync(cancellationToken);
        var faculties = scope.DeanFacultyIds.ToList();
        var departments = scope.HeadDepartmentIds.ToList();
        var candidates = await dbContext.Users
            .AsNoTracking()
            .Select(item => new
            {
                item.Id,
                item.DepartmentId,
                DepartmentFacultyId = item.Department == null ? (Guid?)null : item.Department.FacultyId,
                IsDean = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.Dean),
                AssignmentFaculties = item.RoleAssignments
                    .Select(assignment => assignment.FacultyId ?? (assignment.Department == null ? (Guid?)null : assignment.Department.FacultyId))
                    .ToList()
            })
            .ToListAsync(cancellationToken);
        var result = new List<Guid>();
        foreach (var candidate in candidates)
        {
            if (candidate.DepartmentId.HasValue && candidate.DepartmentFacultyId.HasValue)
            {
                var inScope = departments.Contains(candidate.DepartmentId.Value) || faculties.Contains(candidate.DepartmentFacultyId.Value);
                if (!inScope) continue;
                var isDeanOverTarget = faculties.Contains(candidate.DepartmentFacultyId.Value);
                if (candidate.IsDean && !isDeanOverTarget) continue;
                result.Add(candidate.Id);
                continue;
            }

            if (candidate.AssignmentFaculties.Any(facultyId => facultyId.HasValue && faculties.Contains(facultyId.Value))) result.Add(candidate.Id);
        }

        return result;
    }

    public async Task<bool> HasManagementScopeAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (userId is null) return false;
        return await dbContext.RoleAssignments.AsNoTracking().AnyAsync(item => item.UserId == userId.Value, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Guid>?> GetReadableCourseIdsAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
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

    private async Task<bool> CanActOnDeanTargetAsync(Guid userId, Guid targetUserId, CancellationToken cancellationToken)
    {
        var targetIsDean = await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(item => item.UserId == targetUserId && item.Role == ManagementRole.Dean, cancellationToken);
        if (!targetIsDean) return true;
        return await SharesFacultyWithTargetAsync(userId, targetUserId, cancellationToken);
    }

    private async Task<bool> SharesFacultyWithTargetAsync(Guid userId, Guid targetUserId, CancellationToken cancellationToken)
    {
        var targetFaculties = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.UserId == targetUserId)
            .Select(item => item.FacultyId ?? (item.Department == null ? (Guid?)null : item.Department.FacultyId))
            .ToListAsync(cancellationToken);
        foreach (var facultyId in targetFaculties.Where(item => item.HasValue).Select(item => item!.Value).Distinct())
        {
            if (await IsDeanOfAsync(userId, facultyId, cancellationToken)) return true;
        }

        return false;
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

    private sealed record CourseScope(Guid DepartmentId, Guid FacultyId);
}
