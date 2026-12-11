// Sistem Yöneticisi rolünün akademik rollerle dışlaşmasını, 403 sınırını, veritabanı kısıtlarını, izin bayraklarını ve teknik ayarları doğrular.
using System;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Api.Controllers;
using SDS.Api.Security;
using SDS.Application.AiSuggestions;
using SDS.Application.Courses;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Application.SystemAdministration;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class SystemAdminRoleTests
{
    [Fact]
    public async Task ROL_SystemAdminCannotBeGivenDeanHeadOrStaffRoles()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var admin = fixture.UserId(AccessRole.SystemAdmin);
        var organization = new OrganizationService(fixture.Context, fixture.User(AccessRole.DeanWithoutStaff), fixture.Policy(AccessRole.DeanWithoutStaff), new AuditLog(fixture.Context, fixture.User(AccessRole.DeanWithoutStaff)));
        var head = new CourseService(fixture.Context, fixture.User(AccessRole.OwnDepartmentHead), fixture.Policy(AccessRole.OwnDepartmentHead), new AuditLog(fixture.Context, fixture.User(AccessRole.OwnDepartmentHead)));
        var responsible = new CourseService(fixture.Context, fixture.User(AccessRole.Responsible), fixture.Policy(AccessRole.Responsible), new AuditLog(fixture.Context, fixture.User(AccessRole.Responsible)));
        var adminService = new AdminService(fixture.Context, fixture.User(AccessRole.OwnDepartmentHead), fixture.Policy(AccessRole.OwnDepartmentHead), new AuditLog(fixture.Context, fixture.User(AccessRole.OwnDepartmentHead)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => organization.GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = admin }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => organization.AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = admin }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => head.AssignInstructorAsync(fixture.CourseId, new AssignInstructorRequest(admin), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adminService.AssignCourseAsync(admin, fixture.CourseId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => responsible.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(admin), default));
        Assert.Equal(0, await fixture.Context.CourseStaff.CountAsync(item => item.UserId == admin));
        Assert.Equal(1, await fixture.Context.RoleAssignments.CountAsync(item => item.UserId == admin));
    }

    [Theory]
    [InlineData(AccessRole.DeanWithoutStaff)]
    [InlineData(AccessRole.OwnDepartmentHead)]
    [InlineData(AccessRole.Responsible)]
    [InlineData(AccessRole.Assistant)]
    public async Task ROL_UserWithAcademicRoleCannotBecomeSystemAdmin(AccessRole role)
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, AccessRole.SystemAdmin);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GrantSystemAdminAsync(fixture.UserId(role), default));

        Assert.False(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.UserId(role) && item.Role == ManagementRole.SystemAdmin));
    }

    [Fact]
    public async Task ROL_PlainUserBecomesSystemAdminOnceAndSecondGrantIsConflict()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, AccessRole.SystemAdmin);

        Assert.True(await service.GrantSystemAdminAsync(fixture.SecondNewcomerId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GrantSystemAdminAsync(fixture.SecondNewcomerId, default));

        var assignment = await fixture.Context.RoleAssignments.SingleAsync(item => item.UserId == fixture.SecondNewcomerId);
        Assert.Null(assignment.FacultyId);
        Assert.Null(assignment.DepartmentId);
        Assert.Contains(await fixture.Context.AuditEntries.Select(item => item.Action).ToListAsync(), action => action == AuditActions.SystemAdminGranted);
    }

    [Fact]
    public async Task ROL_DatabaseRejectsSecondSystemAdminRowAndScopedSystemAdminRow()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var adminId = fixture.UserId(AccessRole.SystemAdmin);
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = adminId, Role = ManagementRole.SystemAdmin });
        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Context.SaveChangesAsync());
        fixture.Context.ChangeTracker.Clear();

        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = fixture.SecondNewcomerId, Role = ManagementRole.SystemAdmin, FacultyId = fixture.OwnFacultyId });
        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task ROL_SystemAdminSeesNoAcademicScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.SystemAdmin);

        Assert.True(await policy.IsSystemAdminAsync(default));
        Assert.False(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.CanEditCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.HasManagementScopeAsync(default));
        Assert.Empty(await policy.GetReadableCourseIdsAsync(default) ?? []);
        Assert.False(await fixture.Policy(AccessRole.DeanWithoutStaff).IsSystemAdminAsync(default));
    }

    [Fact]
    public async Task ROL_BoundaryFilterBlocksEveryActionWithoutAllowAttributeForSystemAdmin()
    {
        var actions = typeof(SystemController).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttributes().Any(attribute => attribute is Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute))
                .Select(method => (Type: type, Method: method)))
            .ToList();
        Assert.True(actions.Count > 50);
        var allowedControllers = new[] { typeof(SystemController), typeof(AuthController), typeof(AuditController), typeof(MeController) };

        foreach (var (type, method) in actions)
        {
            var result = RunFilter(type, method, RoleNames.SystemAdmin);
            var expectedAllowed = allowedControllers.Contains(type) || method.IsDefined(typeof(AllowSystemAdminAttribute), true);
            Assert.True(expectedAllowed == (result is null), $"{type.Name}.{method.Name}: SystemAdmin için beklenen {(expectedAllowed ? "izin" : "403")}.");
            if (!expectedAllowed) Assert.Equal(StatusCodes.Status403Forbidden, ((ObjectResult)result!).StatusCode);
            Assert.Null(RunFilter(type, method, RoleNames.Dean));
            Assert.Null(RunFilter(type, method, RoleNames.Instructor));
        }
    }

    [Fact]
    public void ROL_AcademicControllersAreNotMarkedAllowSystemAdmin()
    {
        var allowed = typeof(SystemController).Assembly.GetTypes()
            .Where(type => type.IsDefined(typeof(AllowSystemAdminAttribute), false))
            .Select(type => type.Name)
            .OrderBy(name => name)
            .ToList();

        Assert.Equal(["AuditController", "AuthController", "MeController", "SystemController"], allowed);
        Assert.DoesNotContain(typeof(SystemController).Assembly.GetTypes().SelectMany(type => type.GetMethods()), method => method.DeclaringType != typeof(AuditController) && method.DeclaringType != typeof(AuthController) && method.DeclaringType != typeof(MeController) && method.DeclaringType != typeof(SystemController) && method.IsDefined(typeof(AllowSystemAdminAttribute), false));
    }

    [Fact]
    public void ROL_CourseCreationAndBolognaControllersRequireDepartmentHeadRole()
    {
        foreach (var type in new[] { typeof(BolognaController) })
        {
            Assert.Equal(RoleNames.DepartmentHead, type.GetCustomAttributes<AuthorizeAttribute>().Single().Roles);
        }

        foreach (var name in new[] { nameof(CoursesController.CreateCourse), nameof(CoursesController.OpenTermCourses), nameof(CoursesController.UpdateCourse), nameof(CoursesController.AssignInstructor) })
        {
            var method = typeof(CoursesController).GetMethod(name)!;
            Assert.Equal(RoleNames.DepartmentHead, method.GetCustomAttributes<AuthorizeAttribute>().Single().Roles);
        }
    }

    [Fact]
    public async Task ROL_SystemAdminCreatesDeanAndHeadAccountsWithTemporaryPassword()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, AccessRole.SystemAdmin);

        var dean = await service.CreateAccountAsync(new CreateSystemAccountRequest { FirstName = "Yeni", LastName = "Dekan", Username = "Yeni.Dekan@sds.local", Role = SystemAccountRole.Dean, FacultyId = fixture.OwnFacultyId }, default);
        var head = await service.CreateAccountAsync(new CreateSystemAccountRequest { FirstName = "Yeni", LastName = "Başkan", Username = "yeni.baskan@sds.local", Role = SystemAccountRole.DepartmentHead, DepartmentId = fixture.OtherDepartmentId }, default);

        Assert.Equal("yeni.dekan@sds.local", dean.User.Username);
        Assert.False(string.IsNullOrWhiteSpace(dean.TemporaryPassword));
        var deanUser = await fixture.Context.Users.SingleAsync(item => item.Id == dean.User.Id);
        Assert.True(deanUser.MustChangePassword);
        Assert.NotEqual(dean.TemporaryPassword, deanUser.PasswordHash);
        Assert.Contains(await fixture.Context.RoleAssignments.ToListAsync(), item => item.UserId == dean.User.Id && item.Role == ManagementRole.Dean && item.FacultyId == fixture.OwnFacultyId);
        Assert.Contains(await fixture.Context.RoleAssignments.ToListAsync(), item => item.UserId == head.User.Id && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == fixture.OtherDepartmentId);
        var audit = await fixture.Context.AuditEntries.ToListAsync();
        Assert.DoesNotContain(audit, item => $"{item.OldValue}{item.NewValue}{item.Reason}".Contains(dean.TemporaryPassword, StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAccountAsync(new CreateSystemAccountRequest { FirstName = "Aynı", LastName = "Kişi", Username = "yeni.dekan@sds.local", Role = SystemAccountRole.Dean, FacultyId = fixture.OwnFacultyId }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAccountAsync(new CreateSystemAccountRequest { FirstName = "Eksik", LastName = "Bölüm", Username = "eksik@sds.local", Role = SystemAccountRole.DepartmentHead }, default));
    }

    [Fact]
    public async Task ROL_SystemAdminResetsOnlyDeanAndHeadPasswords()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, AccessRole.SystemAdmin);
        var before = await fixture.Context.Users.AsNoTracking().SingleAsync(item => item.Id == fixture.UserId(AccessRole.OwnDepartmentHead));

        var reset = await service.ResetPasswordAsync(fixture.UserId(AccessRole.OwnDepartmentHead), default);

        Assert.NotNull(reset);
        var after = await fixture.Context.Users.AsNoTracking().SingleAsync(item => item.Id == before.Id);
        Assert.NotEqual(before.PasswordHash, after.PasswordHash);
        Assert.True(after.MustChangePassword);
        Assert.Contains(await fixture.Context.AuditEntries.Select(item => item.Action).ToListAsync(), action => action == AuditActions.PasswordResetBySystem);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ResetPasswordAsync(fixture.UserId(AccessRole.Responsible), default));
        Assert.Null(await service.ResetPasswordAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task ROL_SystemAdminAssignsAndRemovesDean()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, AccessRole.SystemAdmin);

        Assert.True(await service.AssignDeanAsync(new AssignDeanRequest { UserId = fixture.SecondNewcomerId, FacultyId = fixture.OwnFacultyId }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignDeanAsync(new AssignDeanRequest { UserId = fixture.SecondNewcomerId, FacultyId = fixture.OwnFacultyId }, default));
        Assert.True(await service.RemoveDeanAsync(fixture.SecondNewcomerId, fixture.OwnFacultyId, default));
        Assert.False(await service.RemoveDeanAsync(fixture.SecondNewcomerId, fixture.OwnFacultyId, default));
        var actions = await fixture.Context.AuditEntries.Select(item => item.Action).ToListAsync();
        Assert.Contains(AuditActions.DeanGranted, actions);
        Assert.Contains(AuditActions.DeanRevoked, actions);
    }

    [Theory]
    [InlineData(AccessRole.DeanWithoutStaff)]
    [InlineData(AccessRole.OwnDepartmentHead)]
    [InlineData(AccessRole.Responsible)]
    [InlineData(AccessRole.NoRole)]
    public async Task ROL_NonSystemAdminCannotUseSystemService(AccessRole role)
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = SystemService(fixture, role);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetUsersAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetOrganizationAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetTechnicalSettingsAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TestAiConnectionAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResetPasswordAsync(fixture.UserId(AccessRole.OwnDepartmentHead), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GrantSystemAdminAsync(fixture.SecondNewcomerId, default));
    }

    [Fact]
    public async Task ROL_TechnicalSettingsNeverExposeTheKey()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        const string secret = "gizli-anahtar-degeri";
        var settings = GeminiSettings.From(new ConfigurationBuilder().AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
        {
            ["Ai:Provider"] = "Gemini",
            ["Gemini:ApiKey"] = secret,
            ["Gemini:Model"] = "model-a",
            ["Gemini:FallbackModel"] = "model-b"
        }).Build());
        var service = SystemService(fixture, AccessRole.SystemAdmin, new FakeAiClient(), settings);

        var response = await service.GetTechnicalSettingsAsync(default);
        var unset = await SystemService(fixture, AccessRole.SystemAdmin).GetTechnicalSettingsAsync(default);

        Assert.Equal(new TechnicalSettingsResponse("Gemini", "model-a", "model-b", true), response);
        Assert.False(unset.KeyConfigured);
        Assert.DoesNotContain(secret, System.Text.Json.JsonSerializer.Serialize(response));
        Assert.DoesNotContain(typeof(TechnicalSettingsResponse).GetProperties(), property => property.Name.Contains("Key", StringComparison.OrdinalIgnoreCase) && property.PropertyType == typeof(string));
    }

    [Fact]
    public async Task ROL_AiConnectionTestSendsOneMeaninglessWordAndLogsResult()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var ai = new FakeAiClient();
        var service = SystemService(fixture, AccessRole.SystemAdmin, ai);

        var ok = await service.TestAiConnectionAsync(default);

        Assert.True(ok.Success);
        Assert.Equal("sahte-model", ok.Model);
        Assert.Equal("zxqvlorp", Assert.Single(ai.Requests).Prompt);
        ai.Failure = new AiClientException(AiFailure.Timeout, "Yapay zekâ servisi zamanında yanıt vermedi.");
        var failed = await service.TestAiConnectionAsync(default);
        Assert.False(failed.Success);
        Assert.Equal("Yapay zekâ servisi zamanında yanıt vermedi.", failed.Message);
        Assert.Equal(2, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.AiSettingsTested));
    }

    [Fact]
    public async Task ROL_CoursePermissionFlagsFollowPolicyForEveryRole()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var expected = new (AccessRole Role, bool Edit, bool Staff, bool Responsibles)[]
        {
            (AccessRole.Responsible, true, true, false),
            (AccessRole.Assistant, true, false, false),
            (AccessRole.NonStaffInstructor, false, false, false),
            (AccessRole.OwnDepartmentHead, false, false, true),
            (AccessRole.OtherDepartmentHead, false, false, false),
            (AccessRole.DeanWithoutStaff, false, false, false),
            (AccessRole.DeanWhoIsStaff, true, true, false),
            (AccessRole.SystemAdmin, false, false, false)
        };

        foreach (var (role, edit, staff, responsibles) in expected)
        {
            var policy = fixture.Policy(role);
            var flags = (await policy.GetCoursePermissionsAsync([fixture.CourseId], default))[fixture.CourseId];
            Assert.Equal(new CoursePermissions(edit, staff, responsibles), flags);
            Assert.Equal(flags.CanEdit, await policy.CanEditCourseAsync(fixture.CourseId, default));
            Assert.Equal(flags.CanManageStaff, await policy.CanManageCourseStaffAsync(fixture.CourseId, default));
            Assert.Equal(flags.CanManageResponsibles, await policy.CanManageCourseResponsiblesAsync(fixture.CourseId, default));
        }
    }

    [Fact]
    public async Task ROL_CourseResponseCarriesFlagsForReadOnlyDeanAndHead()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        CourseService For(AccessRole role) => new(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));

        var dean = (await For(AccessRole.DeanWithoutStaff).GetCourseAsync(fixture.CourseId, default))!;
        var head = (await For(AccessRole.OwnDepartmentHead).GetCoursesAsync(default)).Single(item => item.Id == fixture.CourseId);
        var responsible = (await For(AccessRole.Responsible).GetCourseAsync(fixture.CourseId, default))!;
        var assistant = (await For(AccessRole.Assistant).GetCourseAsync(fixture.CourseId, default))!;

        Assert.False(dean.CanEdit || dean.CanManageStaff || dean.CanManageResponsibles);
        Assert.False(head.CanEdit || head.CanManageStaff);
        Assert.True(head.CanManageResponsibles);
        Assert.True(responsible.CanEdit && responsible.CanManageStaff);
        Assert.True(assistant.CanEdit);
        Assert.False(assistant.CanManageStaff);
    }

    [Fact]
    public async Task ROL_DeanWhoIsStaffOfCourseActsAsInstructorOnlyThere()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var exams = new ExamService(fixture.Context, fixture.Policy(AccessRole.DeanWhoIsStaff));
        var plainDean = new ExamService(fixture.Context, fixture.Policy(AccessRole.DeanWithoutStaff));
        var request = new SDS.Application.Exams.CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = fixture.TemplateId };

        Assert.NotNull(await exams.CreateExamAsync(fixture.CourseId, request, default));
        Assert.Null(await exams.CreateExamAsync(fixture.OtherCourseId, request, default));
        Assert.Null(await plainDean.CreateExamAsync(fixture.CourseId, request, default));
    }

    private static SystemAdminService SystemService(AccessFixture fixture, AccessRole role, FakeAiClient? ai = null, GeminiSettings? settings = null)
    {
        return new SystemAdminService(
            fixture.Context,
            fixture.Policy(role),
            new AuditLog(fixture.Context, fixture.User(role)),
            ai ?? new FakeAiClient(),
            settings ?? GeminiSettings.From(new ConfigurationBuilder().Build()));
    }

    private static IActionResult? RunFilter(Type controller, MethodInfo method, string role)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"))
        };
        var descriptor = new ControllerActionDescriptor { ControllerTypeInfo = controller.GetTypeInfo(), MethodInfo = method };
        var context = new AuthorizationFilterContext(new ActionContext(httpContext, new RouteData(), descriptor), []);

        new SystemAdminBoundaryFilter().OnAuthorization(context);

        return context.Result;
    }
}
