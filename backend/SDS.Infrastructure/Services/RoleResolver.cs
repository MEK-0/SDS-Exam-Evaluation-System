// Kullanıcının etkin rollerini rol atamaları ve ders personeli kayıtlarından çıkarır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public static class RoleResolver
{
    public static async Task<IReadOnlyList<string>> ResolveAsync(SdsDbContext dbContext, Guid userId, CancellationToken cancellationToken)
    {
        var managementRoles = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => item.Role)
            .Distinct()
            .ToListAsync(cancellationToken);
        var isStaff = await dbContext.CourseStaff.AsNoTracking().AnyAsync(item => item.UserId == userId, cancellationToken);
        return Build(managementRoles.Contains(ManagementRole.Dean), managementRoles.Contains(ManagementRole.DepartmentHead), isStaff, managementRoles.Contains(ManagementRole.SystemAdmin));
    }

    public static IReadOnlyList<string> Build(bool isDean, bool isDepartmentHead, bool isStaff, bool isSystemAdmin = false)
    {
        var roles = new List<string>();
        if (isSystemAdmin) roles.Add(RoleNames.SystemAdmin);
        if (isDean) roles.Add(RoleNames.Dean);
        if (isDepartmentHead) roles.Add(RoleNames.DepartmentHead);
        if (isStaff) roles.Add(RoleNames.Instructor);
        return roles;
    }
}
