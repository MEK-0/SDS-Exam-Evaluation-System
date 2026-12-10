// Sistem Yöneticisinin dekan/bölüm başkanı hesaplarını, dekan atamasını ve salt okunur teknik ayarları yönetmesini sağlar.
using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.AiSuggestions;
using SDS.Application.Security;
using SDS.Application.SystemAdministration;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class SystemAdminService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    IAuditLog auditLog,
    IAiClient aiClient,
    GeminiSettings aiSettings) : ISystemAdminService
{
    private const string ProbePrompt = "zxqvlorp";
    private readonly PasswordHasher<User> passwordHasher = new();

    public async Task<IReadOnlyCollection<SystemUserResponse>> GetUsersAsync(CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var rows = await dbContext.Users
            .AsNoTracking()
            .OrderBy(item => item.DisplayName)
            .Select(item => new
            {
                item.Id,
                item.Username,
                item.DisplayName,
                item.IsActive,
                item.MustChangePassword,
                IsDean = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.Dean),
                IsHead = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.DepartmentHead),
                IsSystemAdmin = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.SystemAdmin),
                IsStaff = item.CourseStaffAssignments.Any()
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new SystemUserResponse(
                row.Id,
                row.Username,
                row.DisplayName,
                row.IsActive,
                row.MustChangePassword,
                RoleResolver.Build(row.IsDean, row.IsHead, row.IsStaff, row.IsSystemAdmin)))
            .ToList();
    }

    public async Task<SystemOrganizationResponse> GetOrganizationAsync(CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var faculties = await dbContext.Faculties.AsNoTracking().Include(item => item.Departments).OrderBy(item => item.Name).ToListAsync(cancellationToken);
        var assignments = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.Role == ManagementRole.Dean || item.Role == ManagementRole.DepartmentHead)
            .Select(item => new { item.Role, item.FacultyId, item.DepartmentId, item.UserId, item.User.DisplayName })
            .ToListAsync(cancellationToken);
        var result = faculties
            .Select(faculty => new SystemFacultyResponse(
                faculty.Id,
                faculty.Name,
                assignments
                    .Where(row => row.Role == ManagementRole.Dean && row.FacultyId == faculty.Id)
                    .Select(row => new SystemPersonRef(row.UserId, row.DisplayName))
                    .ToList(),
                faculty.Departments
                    .OrderBy(department => department.Name)
                    .Select(department => new SystemDepartmentResponse(
                        department.Id,
                        department.Name,
                        assignments
                            .Where(row => row.Role == ManagementRole.DepartmentHead && row.DepartmentId == department.Id)
                            .Select(row => new SystemPersonRef(row.UserId, row.DisplayName))
                            .ToList()))
                    .ToList()))
            .ToList();
        return new SystemOrganizationResponse(result);
    }

    public async Task<CreateManagedUserResponse> CreateAccountAsync(CreateSystemAccountRequest request, CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var isDean = request.Role == SystemAccountRole.Dean;
        var department = await ResolveDepartmentAsync(request, isDean, cancellationToken);
        var facultyId = isDean
            ? await ResolveFacultyIdAsync(request.FacultyId, cancellationToken)
            : department!.FacultyId;
        var username = request.Username.Trim().ToLowerInvariant();
        if (await dbContext.Users.AnyAsync(item => item.Username == username, cancellationToken)) throw new InvalidOperationException("Bu e-posta zaten kayıtlı.");
        var personnelNumber = string.IsNullOrWhiteSpace(request.PersonnelNumber) ? null : request.PersonnelNumber.Trim();
        if (personnelNumber is not null && await dbContext.Users.AnyAsync(item => item.PersonnelNumber == personnelNumber, cancellationToken)) throw new InvalidOperationException("Bu personel numarası zaten kayıtlı.");
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = username,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            DisplayName = $"{request.FirstName.Trim()} {request.LastName.Trim()}",
            PersonnelNumber = personnelNumber,
            IsActive = true,
            MustChangePassword = true,
            DepartmentId = department?.Id,
            CreatedAt = DateTime.UtcNow
        };
        var temporaryPassword = AdminService.CreateTemporaryPassword();
        user.PasswordHash = passwordHasher.HashPassword(user, temporaryPassword);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.Users.Add(user);
        var context = new AuditContext(FacultyId: facultyId);
        await auditLog.WriteAsync(AuditActions.UserCreated, "User", user.Id, null, $"Role={request.Role}", null, cancellationToken, context);
        if (isDean)
        {
            dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = facultyId });
            await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", facultyId, null, $"UserId={user.Id}", null, cancellationToken, context);
        }
        else
        {
            dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = department!.Id });
            await auditLog.WriteAsync(AuditActions.DepartmentHeadAssigned, "Department", department.Id, null, $"UserId={user.Id}", null, cancellationToken, context);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var legacyRole = RoleNames.DeriveLegacyRole(RoleResolver.Build(isDean, !isDean, false));
        var managed = new ManagedUserResponse(user.Id, user.Username, user.DisplayName, user.PersonnelNumber, legacyRole, user.IsActive, user.MustChangePassword, user.DepartmentId);
        return new CreateManagedUserResponse(managed, temporaryPassword);
    }

    public async Task<CreateManagedUserResponse?> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null) return null;
        var isLeadership = await dbContext.RoleAssignments.AnyAsync(
            item => item.UserId == userId && (item.Role == ManagementRole.Dean || item.Role == ManagementRole.DepartmentHead),
            cancellationToken);
        if (!isLeadership) throw new InvalidOperationException("Yalnızca dekan ve bölüm başkanı hesaplarının şifresi buradan sıfırlanabilir.");
        var temporaryPassword = AdminService.CreateTemporaryPassword();
        user.PasswordHash = passwordHasher.HashPassword(user, temporaryPassword);
        user.MustChangePassword = true;
        await auditLog.WriteAsync(AuditActions.PasswordResetBySystem, "User", user.Id, null, null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        var roles = await RoleResolver.ResolveAsync(dbContext, user.Id, cancellationToken);
        var managed = new ManagedUserResponse(user.Id, user.Username, user.DisplayName, user.PersonnelNumber, RoleNames.DeriveLegacyRole(roles), user.IsActive, user.MustChangePassword, user.DepartmentId);
        return new CreateManagedUserResponse(managed, temporaryPassword);
    }

    public async Task<bool> AssignDeanAsync(AssignDeanRequest request, CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        if (!await dbContext.Faculties.AnyAsync(item => item.Id == request.FacultyId, cancellationToken)) return false;
        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.UserId && item.IsActive, cancellationToken);
        if (user is null) return false;
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, user.Id, cancellationToken);
        var exists = await dbContext.RoleAssignments.AnyAsync(
            item => item.UserId == user.Id && item.Role == ManagementRole.Dean && item.FacultyId == request.FacultyId,
            cancellationToken);
        if (exists) throw new InvalidOperationException("Bu kullanıcı zaten fakültenin dekanı.");
        dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = request.FacultyId });
        await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", request.FacultyId, null, $"UserId={user.Id}", null, cancellationToken, new AuditContext(FacultyId: request.FacultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RemoveDeanAsync(Guid userId, Guid facultyId, CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var assignment = await dbContext.RoleAssignments.SingleOrDefaultAsync(
            item => item.UserId == userId && item.Role == ManagementRole.Dean && item.FacultyId == facultyId,
            cancellationToken);
        if (assignment is null) return false;
        dbContext.RoleAssignments.Remove(assignment);
        await auditLog.WriteAsync(AuditActions.DeanRevoked, "Faculty", facultyId, $"UserId={userId}", null, null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> GrantSystemAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == userId && item.IsActive, cancellationToken);
        if (user is null) return false;
        if (await dbContext.RoleAssignments.AnyAsync(item => item.UserId == userId && item.Role == ManagementRole.SystemAdmin, cancellationToken)) throw new InvalidOperationException("Bu kullanıcı zaten Sistem Yöneticisi.");
        await SystemAdminExclusion.EnsureNoAcademicRoleAsync(dbContext, userId, cancellationToken);
        dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = userId, Role = ManagementRole.SystemAdmin });
        await auditLog.WriteAsync(AuditActions.SystemAdminGranted, "User", userId, null, null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<TechnicalSettingsResponse> GetTechnicalSettingsAsync(CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        return new TechnicalSettingsResponse(
            aiSettings.Provider,
            aiSettings.Model,
            aiSettings.FallbackModel,
            !string.IsNullOrWhiteSpace(aiSettings.ApiKey));
    }

    public async Task<AiConnectionTestResponse> TestAiConnectionAsync(CancellationToken cancellationToken)
    {
        await EnsureSystemAdminAsync(cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        var success = false;
        string message;
        try
        {
            var request = new AiJsonRequest(
                "Kısa bir JSON yanıtı üret.",
                ProbePrompt,
                """{"type":"object","properties":{"reply":{"type":"string"}},"required":["reply"]}""");
            await aiClient.GenerateJsonAsync(request, cancellationToken);
            success = true;
            message = "Bağlantı başarılı; yapay zekâ sağlayıcısı yanıt verdi.";
        }
        catch (AiClientException exception)
        {
            message = exception.Message;
        }

        stopwatch.Stop();
        await auditLog.WriteAsync(AuditActions.AiSettingsTested, "AiSettings", null, null, success ? "Success" : $"Failure; {message}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AiConnectionTestResponse(success, aiClient.ModelName, stopwatch.ElapsedMilliseconds, message);
    }

    private async Task EnsureSystemAdminAsync(CancellationToken cancellationToken)
    {
        if (!await accessPolicy.IsSystemAdminAsync(cancellationToken)) throw new UnauthorizedAccessException("Bu işlem için Sistem Yöneticisi yetkisi gerekir.");
    }

    private async Task<Department?> ResolveDepartmentAsync(CreateSystemAccountRequest request, bool isDean, CancellationToken cancellationToken)
    {
        if (isDean) return null;
        if (!request.DepartmentId.HasValue) throw new ArgumentException("Bölüm başkanı hesabı için bölüm seçilmelidir.");
        return await dbContext.Departments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.DepartmentId.Value, cancellationToken)
            ?? throw new ArgumentException("Bölüm bulunamadı.");
    }

    private async Task<Guid> ResolveFacultyIdAsync(Guid? facultyId, CancellationToken cancellationToken)
    {
        if (!facultyId.HasValue) throw new ArgumentException("Dekan hesabı için fakülte seçilmelidir.");
        if (!await dbContext.Faculties.AnyAsync(item => item.Id == facultyId.Value, cancellationToken)) throw new ArgumentException("Fakülte bulunamadı.");
        return facultyId.Value;
    }
}
