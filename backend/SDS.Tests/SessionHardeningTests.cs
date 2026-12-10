// T2-02: pasif kullanıcı reddi, büyük/küçük harf duyarsız giriş, kimlik sağlayıcı ve onaylı rol düşürme davranışlarını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Api.Middleware;
using SDS.Application.Admin;
using SDS.Application.Auth;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class SessionHardeningTests
{
    [Fact]
    public async Task T2_Y6_2_InactiveUserDeniedByEveryPolicyMethod()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var methods = typeof(IAccessPolicy).GetMethods();
        Assert.Equal(18, methods.Length);
        var active = await InvokeAllAsync(fixture, AccessRole.DeanWhoIsStaff, methods);
        Assert.Contains(true, active.Select(item => item.Allowed));
        await SetActiveAsync(fixture, AccessRole.DeanWhoIsStaff, false);

        var inactive = await InvokeAllAsync(fixture, AccessRole.DeanWhoIsStaff, methods);

        foreach (var result in inactive) Assert.False(result.Allowed, result.Name);
    }

    [Fact]
    public async Task T2_Y6_2_InactiveUserTokenRejected()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SetActiveAsync(fixture, AccessRole.Responsible, false);

        foreach (var path in new[] { "/api/courses", "/api/auth/me", "/api/auth/change-password" })
        {
            var (status, nextCalled) = await RunMiddlewareAsync(fixture, AccessRole.Responsible, path);
            Assert.Equal(StatusCodes.Status401Unauthorized, status);
            Assert.False(nextCalled, path);
        }
    }

    [Fact]
    public async Task T2_Y6_2_ReactivatedUserRegainsAccess()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SetActiveAsync(fixture, AccessRole.Responsible, false);
        Assert.False(await fixture.Policy(AccessRole.Responsible).CanReadCourseAsync(fixture.CourseId, default));
        Assert.False((await RunMiddlewareAsync(fixture, AccessRole.Responsible, "/api/courses")).NextCalled);

        await SetActiveAsync(fixture, AccessRole.Responsible, true);

        Assert.True(await fixture.Policy(AccessRole.Responsible).CanReadCourseAsync(fixture.CourseId, default));
        var (status, nextCalled) = await RunMiddlewareAsync(fixture, AccessRole.Responsible, "/api/courses");
        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, status);
    }

    [Fact]
    public async Task T2_Y6_2_ActiveUserWithMustChangePasswordStillBlockedExceptExemptPaths()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var user = await fixture.Context.Users.SingleAsync(item => item.Id == fixture.UserId(AccessRole.Responsible));
        user.MustChangePassword = true;
        await fixture.Context.SaveChangesAsync();

        Assert.Equal(StatusCodes.Status403Forbidden, (await RunMiddlewareAsync(fixture, AccessRole.Responsible, "/api/courses")).Status);
        Assert.True((await RunMiddlewareAsync(fixture, AccessRole.Responsible, "/api/auth/me")).NextCalled);
        Assert.True((await RunMiddlewareAsync(fixture, AccessRole.Responsible, "/api/auth/change-password")).NextCalled);
    }

    [Fact]
    public async Task T2_Y6_2_LoginIsCaseInsensitive()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var user = await fixture.AddUserAsync("giris", null);
        user.Username = "giris.kisi@sds.local";
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Parola123!");
        await fixture.Context.SaveChangesAsync();
        var service = new AuthService(fixture.Context, CreateConfiguration());

        var mixed = await service.LoginAsync(new LoginRequest { Username = "  Giris.KISI@SDS.local ", Password = "Parola123!" }, default);
        var lower = await service.LoginAsync(new LoginRequest { Username = "giris.kisi@sds.local", Password = "Parola123!" }, default);
        var wrong = await service.LoginAsync(new LoginRequest { Username = "Giris.KISI@SDS.local", Password = "yanlis" }, default);

        Assert.NotNull(mixed);
        Assert.NotNull(lower);
        Assert.Equal(lower!.User.Id, mixed!.User.Id);
        Assert.Null(wrong);
    }

    [Fact]
    public async Task T2_Y6_2_IdentityProviderRejectsInactiveUserAndReturnsOnlyIdentity()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var user = await fixture.AddUserAsync("saglayici", null);
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Parola123!");
        await fixture.Context.SaveChangesAsync();
        IIdentityProvider provider = new LocalPasswordIdentityProvider(fixture.Context);

        var identity = await provider.AuthenticateAsync("SAGLAYICI@sds.local", "Parola123!", default);
        user.IsActive = false;
        await fixture.Context.SaveChangesAsync();
        var inactive = await provider.AuthenticateAsync("saglayici@sds.local", "Parola123!", default);

        Assert.Equal(user.Id, identity!.UserId);
        Assert.Equal(AuthSource.Local, user.AuthSource);
        Assert.Null(inactive);
    }

    [Fact]
    public async Task T2_Y6_2_RoleDemotionWithoutConfirmationReturns409AndDeletesNothing()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var targetId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        var admin = Admin(fixture, AccessRole.DeanWithoutStaff);
        var request = DemotionRequest(fixture, targetId);

        var withoutIds = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.UpdateUserAsync(targetId, request, default));
        request.RevokedAssignmentIds = fixture.Context.RoleAssignments.Where(item => item.UserId == targetId).Select(item => item.Id).ToList();
        var withoutReason = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.UpdateUserAsync(targetId, request, default));

        Assert.Contains("1 yönetim atamasını", withoutIds.Message);
        Assert.Contains("gerekçe", withoutReason.Message);
        Assert.Equal(1, await fixture.Context.RoleAssignments.CountAsync(item => item.UserId == targetId));
        Assert.Empty(fixture.Context.AuditEntries);
    }

    [Fact]
    public async Task T2_Y6_5_RoleDemotionWritesAuditPerAssignment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var targetId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = targetId, Role = ManagementRole.DepartmentHead, DepartmentId = fixture.OtherDepartmentId });
        await fixture.Context.SaveChangesAsync();
        var ids = await fixture.Context.RoleAssignments.Where(item => item.UserId == targetId).Select(item => item.Id).ToListAsync();
        var request = DemotionRequest(fixture, targetId);
        request.RevokedAssignmentIds = ids;
        request.Reason = "Görev değişikliği";

        var response = await Admin(fixture, AccessRole.DeanWithoutStaff).UpdateUserAsync(targetId, request, default);

        Assert.NotNull(response);
        Assert.Empty(await fixture.Context.RoleAssignments.Where(item => item.UserId == targetId).ToListAsync());
        var entries = await fixture.Context.AuditEntries.ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, item => item.Action == AuditActions.DeanRevoked && item.TargetId == fixture.OwnFacultyId);
        Assert.Contains(entries, item => item.Action == AuditActions.DepartmentHeadRemoved && item.TargetId == fixture.OtherDepartmentId);
        foreach (var entry in entries)
        {
            Assert.Equal("Görev değişikliği", entry.Reason);
            Assert.Equal(fixture.UserId(AccessRole.DeanWithoutStaff), entry.ActorUserId);
            Assert.Contains($"UserId={targetId}", entry.OldValue);
            Assert.Contains("Role=", entry.OldValue);
        }
    }

    [Fact]
    public async Task T2_Y6_5_DemotionRemovesOnlyListedAssignments()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var targetId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        var headAssignment = new RoleAssignment { Id = Guid.NewGuid(), UserId = targetId, Role = ManagementRole.DepartmentHead, DepartmentId = fixture.OtherDepartmentId };
        fixture.Context.RoleAssignments.Add(headAssignment);
        await fixture.Context.SaveChangesAsync();
        var request = DemotionRequest(fixture, targetId);
        request.RevokedAssignmentIds = [headAssignment.Id];
        request.Reason = "Bölüm başkanlığı sona erdi";

        await Admin(fixture, AccessRole.DeanWithoutStaff).UpdateUserAsync(targetId, request, default);

        var remaining = await fixture.Context.RoleAssignments.Where(item => item.UserId == targetId).ToListAsync();
        Assert.Single(remaining);
        Assert.Equal(ManagementRole.Dean, remaining[0].Role);
        Assert.Single(fixture.Context.AuditEntries);
    }

    [Fact]
    public async Task T2_Y6_5_DemotionCannotRemoveAssignmentsOutOfScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var targetId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        var foreignAssignment = new RoleAssignment { Id = Guid.NewGuid(), UserId = targetId, Role = ManagementRole.Dean, FacultyId = fixture.ForeignFacultyId };
        fixture.Context.RoleAssignments.Add(foreignAssignment);
        await fixture.Context.SaveChangesAsync();
        var ownAssignmentId = await fixture.Context.RoleAssignments.Where(item => item.UserId == targetId && item.FacultyId == fixture.OwnFacultyId).Select(item => item.Id).SingleAsync();
        var request = DemotionRequest(fixture, targetId);
        request.RevokedAssignmentIds = [ownAssignmentId, foreignAssignment.Id];
        request.Reason = "Deneme";
        var admin = Admin(fixture, AccessRole.DeanWithoutStaff);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.UpdateUserAsync(targetId, request, default));

        Assert.Contains("kapsamınız dışında", error.Message);
        Assert.Equal(2, await fixture.Context.RoleAssignments.CountAsync(item => item.UserId == targetId));
        Assert.Empty(fixture.Context.AuditEntries);

        request.RevokedAssignmentIds = [ownAssignmentId];
        await admin.UpdateUserAsync(targetId, request, default);

        var remaining = await fixture.Context.RoleAssignments.Where(item => item.UserId == targetId).ToListAsync();
        Assert.Equal(foreignAssignment.Id, Assert.Single(remaining).Id);
    }

    [Fact]
    public async Task T2_Y6_2_RoleAssignmentsEndpointIsScopedAndDeniesUnauthorizedUsers()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var targetId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = targetId, Role = ManagementRole.Dean, FacultyId = fixture.ForeignFacultyId });
        await fixture.Context.SaveChangesAsync();

        var listed = await Admin(fixture, AccessRole.DeanWithoutStaff).GetUserRoleAssignmentsAsync(targetId, default);

        var item = Assert.Single(listed!);
        Assert.Equal(fixture.OwnFacultyId, item.FacultyId);
        Assert.Equal("Dean", item.Role);
        Assert.Null(await Admin(fixture, AccessRole.ForeignDean).GetUserRoleAssignmentsAsync(fixture.NewcomerId, default));
        Assert.Null(await Admin(fixture, AccessRole.OwnDepartmentHead).GetUserRoleAssignmentsAsync(targetId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.Responsible).GetUserRoleAssignmentsAsync(targetId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.NoRole).GetUserRoleAssignmentsAsync(targetId, default));
    }

    [Fact]
    public async Task T2_Y6_2_GetUserCoursesGoesThroughPolicy()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var own = await Admin(fixture, AccessRole.DeanWithoutStaff).GetUserCoursesAsync(fixture.NewcomerId, default);

        Assert.Contains(own, item => item.Id == fixture.CourseId && item.IsAssigned);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.ForeignDean).GetUserCoursesAsync(fixture.NewcomerId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.OtherDepartmentHead).GetUserCoursesAsync(fixture.NewcomerId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.Assistant).GetUserCoursesAsync(fixture.NewcomerId, default));
    }

    [Fact]
    public async Task T2_Y6_2_InactiveManagerCannotUseAdminService()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SetActiveAsync(fixture, AccessRole.DeanWithoutStaff, false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.DeanWithoutStaff).GetUsersAsync(null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.DeanWithoutStaff).GetUserRoleAssignmentsAsync(fixture.NewcomerId, default));
    }

    private static AdminService Admin(AccessFixture fixture, AccessRole role)
    {
        return new AdminService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
    }

    private static UpdateManagedUserRequest DemotionRequest(AccessFixture fixture, Guid userId)
    {
        var user = fixture.Context.Users.Single(item => item.Id == userId);
        return new UpdateManagedUserRequest
        {
            FirstName = "Güncel",
            LastName = "Kişi",
            Username = user.Username,
            Role = UserRole.Instructor,
            DepartmentId = null,
            IsActive = true
        };
    }

    private static async Task SetActiveAsync(AccessFixture fixture, AccessRole role, bool isActive)
    {
        var user = await fixture.Context.Users.SingleAsync(item => item.Id == fixture.UserId(role));
        user.IsActive = isActive;
        await fixture.Context.SaveChangesAsync();
    }

    private static async Task<(int Status, bool NextCalled)> RunMiddlewareAsync(AccessFixture fixture, AccessRole role, string path)
    {
        var nextCalled = false;
        var middleware = new PasswordChangeRequiredMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new System.IO.MemoryStream();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, fixture.UserId(role).ToString())], "test"));
        await middleware.InvokeAsync(context, fixture.Context, fixture.User(role));
        return (context.Response.StatusCode, nextCalled);
    }

    private static async Task<List<(string Name, bool Allowed)>> InvokeAllAsync(AccessFixture fixture, AccessRole role, MethodInfo[] methods)
    {
        var policy = fixture.Policy(role);
        var results = new List<(string, bool)>();
        foreach (var method in methods)
        {
            var arguments = method.GetParameters()
                .Select(parameter => parameter.ParameterType == typeof(Guid)
                    ? ArgumentFor(fixture, method.Name, role)
                    : parameter.ParameterType == typeof(IReadOnlyCollection<Guid>)
                        ? new List<Guid> { fixture.CourseId }
                        : (object)default(System.Threading.CancellationToken))
                .ToArray();
            var task = (Task)method.Invoke(policy, arguments)!;
            await task;
            var value = task.GetType().GetProperty("Result")!.GetValue(task);
            results.Add((method.Name, IsAllowed(value)));
        }

        return results;
    }

    private static Guid ArgumentFor(AccessFixture fixture, string method, AccessRole role)
    {
        return method switch
        {
            "CanCreateCourseAsync" or "CanManageDepartmentAsync" or "CanAddUserToDepartmentAsync" => fixture.OwnDepartmentId,
            "CanManageFacultyAsync" => fixture.OwnFacultyId,
            "CanManageUserAsync" => fixture.NewcomerId,
            _ => fixture.CourseId
        };
    }

    private static bool IsAllowed(object? value)
    {
        return value switch
        {
            null => false,
            bool flag => flag,
            ManagementScope scope => scope.DeanFacultyIds.Count > 0 || scope.HeadDepartmentIds.Count > 0,
            IReadOnlyCollection<Guid> ids => ids.Count > 0,
            IReadOnlyDictionary<Guid, CoursePermissions> permissions => permissions.Values.Any(item => item.CanEdit || item.CanManageStaff || item.CanManageResponsibles),
            _ => true
        };
    }

    private static IConfiguration CreateConfiguration()
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "local-development-key-with-more-than-32-chars",
            ["Jwt:Issuer"] = "SDS.Api",
            ["Jwt:Audience"] = "SDS.Frontend",
            ["Jwt:ExpirationMinutes"] = "30"
        }).Build();
    }
}
