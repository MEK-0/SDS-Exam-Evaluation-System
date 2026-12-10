// Sistem Yöneticisi ile akademik rollerin (dekan, bölüm başkanı, ders personeli) aynı kullanıcıda birleşmesini engeller.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public static class SystemAdminExclusion
{
    public const string AcademicRoleBlocked = "Sistem Yöneticisi hesabına akademik rol veya ders görevi verilemez.";

    public const string SystemRoleBlocked = "Dekan, bölüm başkanı veya ders personeli olan kullanıcı Sistem Yöneticisi yapılamaz.";

    public static async Task EnsureNotSystemAdminAsync(SdsDbContext dbContext, Guid userId, CancellationToken cancellationToken)
    {
        var isSystemAdmin = await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(item => item.UserId == userId && item.Role == ManagementRole.SystemAdmin, cancellationToken);
        if (isSystemAdmin) throw new InvalidOperationException(AcademicRoleBlocked);
    }

    public static async Task EnsureNoAcademicRoleAsync(SdsDbContext dbContext, Guid userId, CancellationToken cancellationToken)
    {
        var hasManagement = await dbContext.RoleAssignments
            .AsNoTracking()
            .AnyAsync(item => item.UserId == userId && item.Role != ManagementRole.SystemAdmin, cancellationToken);
        var hasStaff = await dbContext.CourseStaff.AsNoTracking().AnyAsync(item => item.UserId == userId, cancellationToken);
        if (hasManagement || hasStaff) throw new InvalidOperationException(SystemRoleBlocked);
    }
}
