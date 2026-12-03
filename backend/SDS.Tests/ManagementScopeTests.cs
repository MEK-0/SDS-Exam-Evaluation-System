// T1-05: Dekanlık, Bölüm Başkanı, Sorumlu ve Yardımcı yönetim işlemlerinin kapsamını, denetim kayıtlarını ve kullanıcı yanıtını doğrular.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Api.Controllers;
using SDS.Application.Admin;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.OpticalTemplates;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ManagementScopeTests
{
    private static CourseService Courses(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

    private static OrganizationService Organization(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

    private static AdminService Admin(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

    private static ExamService Exams(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

    private static CreateExamRequest ExamRequest(AccessFixture f) => new() { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = f.TemplateId };

    [Fact]
    public async Task KK2_ResponsibleCanAssignAndRemoveAssistant()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var courses = Courses(fixture, AccessRole.Responsible);

        Assert.True(await courses.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.SecondNewcomerId), default));
        var row = await fixture.Context.CourseStaff.SingleAsync(item => item.CourseId == fixture.CourseId && item.UserId == fixture.SecondNewcomerId);
        Assert.Equal(CourseStaffKind.Assistant, row.Kind);
        Assert.Equal(fixture.UserId(AccessRole.Responsible), row.AssignedByUserId);
        var staff = await courses.GetStaffAsync(fixture.CourseId, default);
        Assert.Contains(staff!, item => item.UserId == fixture.SecondNewcomerId && item.Kind == CourseStaffKind.Assistant);
        Assert.Contains(staff!, item => item.UserId == fixture.UserId(AccessRole.Responsible) && item.Kind == CourseStaffKind.Responsible);

        Assert.True(await courses.RemoveAssistantAsync(fixture.CourseId, fixture.SecondNewcomerId, default));
        Assert.False(await fixture.Context.CourseStaff.AnyAsync(item => item.CourseId == fixture.CourseId && item.UserId == fixture.SecondNewcomerId));
    }

    [Fact]
    public async Task KK2_AssistantAddAlreadyStaffReturnsConflict()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var courses = Courses(fixture, AccessRole.Responsible);

        var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(() => courses.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.NewcomerId), default));
        var responsible = await Assert.ThrowsAsync<InvalidOperationException>(() => courses.RemoveAssistantAsync(fixture.CourseId, fixture.UserId(AccessRole.Responsible), default));

        Assert.Equal("Bu kullanıcı zaten dersin personeli.", duplicate.Message);
        Assert.Contains("yardımcı değil", responsible.Message);
    }

    [Fact]
    public async Task KK2_AssistantCannotAssignAssistant()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var courses = Courses(fixture, AccessRole.Assistant);

        Assert.False(await courses.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.SecondNewcomerId), default));
        Assert.False(await courses.RemoveAssistantAsync(fixture.CourseId, fixture.NewcomerId, default));
        Assert.False(await courses.AssignInstructorAsync(fixture.CourseId, new AssignInstructorRequest(fixture.SecondNewcomerId), default));
        Assert.False(await fixture.Context.CourseStaff.AnyAsync(item => item.UserId == fixture.SecondNewcomerId));
        Assert.True(await fixture.Context.CourseStaff.AnyAsync(item => item.UserId == fixture.NewcomerId));
    }

    [Fact]
    public async Task KK2_UnassignedInstructorAndNoRoleCannotUseAssistantEndpoints()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        foreach (var role in new[] { AccessRole.NonStaffInstructor, AccessRole.NoRole, AccessRole.OtherDepartmentHead, AccessRole.ForeignDean })
        {
            var courses = Courses(fixture, role);
            Assert.False(await courses.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.SecondNewcomerId), default));
            Assert.False(await courses.RemoveAssistantAsync(fixture.CourseId, fixture.NewcomerId, default));
            Assert.Null(await courses.GetStaffAsync(fixture.CourseId, default));
        }
    }

    [Fact]
    public async Task KK2_AssistantHasSameExamAccessAsResponsible()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant })
        {
            Assert.NotNull(await Exams(fixture, role).GetCourseExamsAsync(fixture.CourseId, default));
            Assert.NotNull(await Exams(fixture, role).CreateExamAsync(fixture.CourseId, ExamRequest(fixture), default));
            Assert.True(await fixture.Policy(role).CanEditCourseAsync(fixture.CourseId, default));
            Assert.True(await fixture.Policy(role).CanReadCourseAsync(fixture.CourseId, default));
        }
    }

    [Fact]
    public async Task KK2_RemovedAssistantLosesAccess()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        Assert.NotNull(await Exams(fixture, AccessRole.Assistant).GetCourseExamsAsync(fixture.CourseId, default));

        Assert.True(await Courses(fixture, AccessRole.Responsible).RemoveAssistantAsync(fixture.CourseId, fixture.UserId(AccessRole.Assistant), default));

        Assert.Null(await Exams(fixture, AccessRole.Assistant).GetCourseExamsAsync(fixture.CourseId, default));
        Assert.Null(await Exams(fixture, AccessRole.Assistant).CreateExamAsync(fixture.CourseId, ExamRequest(fixture), default));
        Assert.Null(await Courses(fixture, AccessRole.Assistant).GetStaffAsync(fixture.CourseId, default));
    }

    [Fact]
    public async Task Y2_28_AssistantCannotAccessManagement()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var role = AccessRole.Assistant;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, role).GetUsersAsync(null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, role).GetGradingPolicyAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).CreateDepartmentAsync(fixture.OwnFacultyId, new SaveDepartmentRequest { Name = "Yeni Bölüm" }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).ChangeTermStatusAsync(fixture.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, role).CreateUserAsync(NewUserRequest(UserRole.Instructor, fixture.OwnDepartmentId), default));
        Assert.Empty((await Organization(fixture, role).GetOrganizationAsync(default)).Faculties);
        Assert.Empty(fixture.Context.AuditEntries);
    }

    [Fact]
    public async Task T1_05_DepartmentHeadCannotUseDeanOnlyServices()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var role = AccessRole.OwnDepartmentHead;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, role).GetGradingPolicyAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, role).GetOpticalSettingsAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).CreateAcademicYearAsync(new CreateAcademicYearRequest { Name = "2030-2031" }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).CreateTermAsync(new CreateTermRequest { AcademicYearId = fixture.AcademicYearId, Season = TermSeason.Spring }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).RevokeDeanAsync(fixture.OwnFacultyId, fixture.UserId(AccessRole.DeanWithoutStaff), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new OpticalTemplateService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role))).SetDefaultAsync(fixture.TemplateId, default));
    }

    [Fact]
    public void T1_05_DeanOnlyActionsDeclareDeanRole()
    {
        var expected = new[]
        {
            (typeof(OrganizationController), "CreateAcademicYear"),
            (typeof(OrganizationController), "CreateTerm"),
            (typeof(OrganizationController), "ChangeTermStatus"),
            (typeof(OrganizationController), "CreateDepartment"),
            (typeof(OrganizationController), "RenameDepartment"),
            (typeof(OrganizationController), "AssignDepartmentHead"),
            (typeof(OrganizationController), "RemoveDepartmentHead"),
            (typeof(OrganizationController), "GrantDean"),
            (typeof(OrganizationController), "RevokeDean"),
            (typeof(AdminController), "GetGradingPolicy"),
            (typeof(AdminController), "GetGradingPolicyVersions"),
            (typeof(AdminController), "UpdateGradingPolicy"),
            (typeof(AdminController), "GetOpticalSettings"),
            (typeof(AdminController), "UpdateOpticalSettings"),
            (typeof(OpticalTemplatesController), "Create"),
            (typeof(OpticalTemplatesController), "Update"),
            (typeof(OpticalTemplatesController), "SetDefault"),
            (typeof(OpticalTemplatesController), "ClearDefault"),
            (typeof(OpticalTemplatesController), "Copy")
        };

        foreach (var (controller, name) in expected)
        {
            var action = controller.GetMethod(name)!;
            var roles = action.GetCustomAttributes<AuthorizeAttribute>().Select(item => item.Roles).ToList();
            Assert.Contains(RoleNames.Dean, roles);
        }
    }

    [Fact]
    public async Task K21_DepartmentHeadCreatesCourseOnlyInOwnDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var courses = Courses(fixture, AccessRole.OwnDepartmentHead);

        var created = await courses.CreateCourseAsync(new CreateCourseRequest { Code = "BLM900", Name = "Yeni Ders", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.OwnDepartmentId }, default);
        Assert.Equal(fixture.OwnDepartmentId, created.DepartmentId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => courses.CreateCourseAsync(new CreateCourseRequest { Code = "BLM901", Name = "Başka", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.OtherDepartmentId }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => courses.CreateCourseAsync(new CreateCourseRequest { Code = "BLM902", Name = "Yabancı", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.ForeignDepartmentId }, default));

        Assert.True(await courses.AssignInstructorAsync(created.Id, new AssignInstructorRequest(fixture.SecondNewcomerId), default));
        Assert.True(await fixture.Context.CourseStaff.AnyAsync(item => item.CourseId == created.Id && item.UserId == fixture.SecondNewcomerId && item.Kind == CourseStaffKind.Responsible));
        Assert.False(await courses.AssignInstructorAsync(fixture.OtherCourseId, new AssignInstructorRequest(fixture.SecondNewcomerId), default));
    }

    [Fact]
    public async Task K21_ResponsibleAndAssistantCannotCreateCourseOrAssignResponsible()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.NoRole })
        {
            var courses = Courses(fixture, role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => courses.CreateCourseAsync(new CreateCourseRequest { Code = "YET" + role, Name = "Yetkisiz", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.OwnDepartmentId }, default));
            Assert.False(await courses.AssignInstructorAsync(fixture.CourseId, new AssignInstructorRequest(fixture.SecondNewcomerId), default));
        }
    }

    [Fact]
    public async Task Y2_4_DeanAssignsDepartmentHead()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);

        var assigned = await dean.AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default);

        Assert.NotNull(assigned);
        Assert.Equal(ManagementRole.DepartmentHead, assigned!.Role);
        Assert.True(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.NewcomerId && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == fixture.OwnDepartmentId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dean.AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, AccessRole.OwnDepartmentHead).AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.SecondNewcomerId }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, AccessRole.ForeignDean).AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.SecondNewcomerId }, default));

        Assert.True(await dean.RemoveDepartmentHeadAsync(fixture.OwnDepartmentId, fixture.NewcomerId, default));
        Assert.False(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.NewcomerId));
        Assert.False(await dean.RemoveDepartmentHeadAsync(fixture.OwnDepartmentId, fixture.NewcomerId, default));
    }

    [Fact]
    public async Task R3_1_DeanGrantAndRevokeWork()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);

        var granted = await dean.GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default);
        Assert.NotNull(granted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => dean.GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default));
        Assert.True(await dean.RevokeDeanAsync(fixture.OwnFacultyId, fixture.UserId(AccessRole.DeanWhoIsStaff), default));
        Assert.False(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.UserId(AccessRole.DeanWhoIsStaff) && item.Role == ManagementRole.Dean));
    }

    [Fact]
    public async Task R3_1_LastDeanCannotBeRemoved()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var otherDeanId = fixture.UserId(AccessRole.DeanWhoIsStaff);
        var otherDean = await fixture.Context.Users.SingleAsync(item => item.Id == otherDeanId);
        otherDean.IsActive = false;
        await fixture.Context.SaveChangesAsync();
        var actorId = fixture.UserId(AccessRole.DeanWithoutStaff);
        var soleActor = Organization(fixture, AccessRole.DeanWithoutStaff);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => soleActor.RevokeDeanAsync(fixture.OwnFacultyId, actorId, default));

        Assert.Equal("Fakültenin son Dekanlık yetkisi kaldırılamaz.", error.Message);
        Assert.True(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == actorId && item.Role == ManagementRole.Dean));
        Assert.Empty(fixture.Context.AuditEntries);
    }

    [Fact]
    public async Task R3_1_DeanCannotRemoveOwnDeanRole()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var selfId = fixture.UserId(AccessRole.DeanWithoutStaff);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Organization(fixture, AccessRole.DeanWithoutStaff).RevokeDeanAsync(fixture.OwnFacultyId, selfId, default));

        Assert.Equal("Kendi Dekanlık yetkinizi kaldıramazsınız.", error.Message);
        Assert.True(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == selfId && item.Role == ManagementRole.Dean));
    }

    [Fact]
    public async Task Y6_7_AssistantAssignmentWritesAuditEntry()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var courses = Courses(fixture, AccessRole.Responsible);
        var actorId = fixture.UserId(AccessRole.Responsible);

        await courses.AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.SecondNewcomerId), default);
        await courses.RemoveAssistantAsync(fixture.CourseId, fixture.SecondNewcomerId, default);
        await Courses(fixture, AccessRole.Assistant).AddAssistantAsync(fixture.CourseId, new AddAssistantRequest(fixture.SecondNewcomerId), default);

        var entries = await fixture.Context.AuditEntries.OrderBy(item => item.CreatedAt).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Equal(AuditActions.AssistantAssigned, entries[0].Action);
        Assert.Equal(AuditActions.AssistantRemoved, entries[1].Action);
        Assert.All(entries, entry =>
        {
            Assert.Equal(actorId, entry.ActorUserId);
            Assert.Equal("Course", entry.TargetType);
            Assert.Equal(fixture.CourseId, entry.TargetId);
            Assert.Contains(fixture.SecondNewcomerId.ToString(), entry.NewValue ?? entry.OldValue);
        });
    }

    [Fact]
    public async Task Y6_7_ResponsibleAssignmentWritesAuditEntry()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        Assert.True(await Courses(fixture, AccessRole.OwnDepartmentHead).AssignInstructorAsync(fixture.CourseId, new AssignInstructorRequest(fixture.SecondNewcomerId), default));
        Assert.True(await Admin(fixture, AccessRole.DeanWithoutStaff).RemoveCourseAsync(fixture.SecondNewcomerId, fixture.CourseId, default));

        var actions = await fixture.Context.AuditEntries.OrderBy(item => item.CreatedAt).Select(item => item.Action).ToListAsync();
        Assert.Equal([AuditActions.ResponsibleAssigned, AuditActions.ResponsibleRemoved], actions);
    }

    [Fact]
    public async Task Y6_7_RoleAssignmentWritesAuditEntry()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);
        var actorId = fixture.UserId(AccessRole.DeanWithoutStaff);

        await dean.AssignDepartmentHeadAsync(fixture.OwnDepartmentId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default);
        await dean.RemoveDepartmentHeadAsync(fixture.OwnDepartmentId, fixture.NewcomerId, default);
        await dean.GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = fixture.NewcomerId }, default);
        await dean.RevokeDeanAsync(fixture.OwnFacultyId, fixture.NewcomerId, default);
        await dean.ChangeTermStatusAsync(fixture.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, AccessRole.OwnDepartmentHead).GrantDeanAsync(fixture.OwnFacultyId, new AssignRoleRequest { UserId = fixture.SecondNewcomerId }, default));

        var entries = await fixture.Context.AuditEntries.OrderBy(item => item.CreatedAt).ToListAsync();
        Assert.Equal(
            [AuditActions.DepartmentHeadAssigned, AuditActions.DepartmentHeadRemoved, AuditActions.DeanGranted, AuditActions.DeanRevoked, AuditActions.TermStatusChanged],
            entries.Select(item => item.Action).ToArray());
        Assert.All(entries, entry => Assert.Equal(actorId, entry.ActorUserId));
        Assert.Equal("Open", entries[4].OldValue);
        Assert.Equal("Closed", entries[4].NewValue);
    }

    [Fact]
    public async Task Y2_2_TermStatusTransitions()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);

        async Task<TermStatus> Change(TermStatus status) => (await dean.ChangeTermStatusAsync(fixture.TermId, new ChangeTermStatusRequest { Status = status }, default))!.Status;
        async Task Rejected(TermStatus status) => await Assert.ThrowsAsync<InvalidOperationException>(() => dean.ChangeTermStatusAsync(fixture.TermId, new ChangeTermStatusRequest { Status = status }, default));

        await Rejected(TermStatus.Open);
        await Rejected(TermStatus.Archived);
        Assert.Equal(TermStatus.Closed, await Change(TermStatus.Closed));
        Assert.Equal(TermStatus.Open, await Change(TermStatus.Open));
        Assert.Equal(TermStatus.Closed, await Change(TermStatus.Closed));
        Assert.Equal(TermStatus.Archived, await Change(TermStatus.Archived));
        await Rejected(TermStatus.Open);
        await Rejected(TermStatus.Closed);
        await Rejected(TermStatus.Archived);
        Assert.Null(await dean.ChangeTermStatusAsync(Guid.NewGuid(), new ChangeTermStatusRequest { Status = TermStatus.Closed }, default));
    }

    [Fact]
    public async Task Y2_1_DeanCreatesAcademicYearAndTermOnlyOnce()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);

        var year = await dean.CreateAcademicYearAsync(new CreateAcademicYearRequest { Name = "2027-2028", IsActive = true }, default);
        var term = await dean.CreateTermAsync(new CreateTermRequest { AcademicYearId = year.Id, Season = TermSeason.Spring }, default);

        Assert.Equal(TermStatus.Open, term!.Status);
        Assert.Equal(TermSeason.Spring, term.Season);
        Assert.Equal(1, await fixture.Context.AcademicYears.CountAsync(item => item.IsActive));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dean.CreateAcademicYearAsync(new CreateAcademicYearRequest { Name = "2027-2028" }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dean.CreateTermAsync(new CreateTermRequest { AcademicYearId = year.Id, Season = TermSeason.Spring }, default));
        Assert.Null(await dean.CreateTermAsync(new CreateTermRequest { AcademicYearId = Guid.NewGuid(), Season = TermSeason.Fall }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, AccessRole.NoRole).CreateAcademicYearAsync(new CreateAcademicYearRequest { Name = "2040-2041" }, default));
    }

    [Fact]
    public async Task Y2_3_DepartmentCreateRenameDeanOnly()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Organization(fixture, AccessRole.DeanWithoutStaff);

        var created = await dean.CreateDepartmentAsync(fixture.OwnFacultyId, new SaveDepartmentRequest { Name = "Yazılım Mühendisliği" }, default);
        var renamed = await dean.RenameDepartmentAsync(created!.Id, new SaveDepartmentRequest { Name = "Bilgisayar Mühendisliği" }, default);

        Assert.Equal("Bilgisayar Mühendisliği", renamed!.Name);
        Assert.Equal("Bilgisayar Mühendisliği", (await fixture.Context.Departments.SingleAsync(item => item.Id == created.Id)).Name);
        await Assert.ThrowsAsync<InvalidOperationException>(() => dean.CreateDepartmentAsync(fixture.OwnFacultyId, new SaveDepartmentRequest { Name = "Bilgisayar Mühendisliği" }, default));
        Assert.Null(await dean.RenameDepartmentAsync(Guid.NewGuid(), new SaveDepartmentRequest { Name = "Yok" }, default));
        foreach (var role in new[] { AccessRole.OwnDepartmentHead, AccessRole.ForeignDean, AccessRole.Responsible, AccessRole.NoRole })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).CreateDepartmentAsync(fixture.OwnFacultyId, new SaveDepartmentRequest { Name = "Yetkisiz" + role }, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Organization(fixture, role).RenameDepartmentAsync(created.Id, new SaveDepartmentRequest { Name = "Yetkisiz" + role }, default));
        }
    }

    [Fact]
    public async Task Y2_1_OrganizationReadFollowsCallerScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var dean = await Organization(fixture, AccessRole.DeanWithoutStaff).GetOrganizationAsync(default);
        var head = await Organization(fixture, AccessRole.OwnDepartmentHead).GetOrganizationAsync(default);
        var foreignDean = await Organization(fixture, AccessRole.ForeignDean).GetOrganizationAsync(default);

        var deanFaculty = Assert.Single(dean.Faculties);
        Assert.Equal(fixture.OwnFacultyId, deanFaculty.Id);
        Assert.Contains(deanFaculty.Departments, item => item.Id == fixture.OwnDepartmentId);
        Assert.Contains(deanFaculty.Departments, item => item.Id == fixture.OtherDepartmentId);
        Assert.Contains(deanFaculty.Departments.Single(item => item.Id == fixture.OtherDepartmentId).Heads, item => item.UserId == fixture.UserId(AccessRole.OtherDepartmentHead));
        Assert.Contains(deanFaculty.AcademicYears, item => item.Terms.Any(term => term.Id == fixture.TermId));
        var headDepartment = Assert.Single(Assert.Single(head.Faculties).Departments);
        Assert.Equal(fixture.OwnDepartmentId, headDepartment.Id);
        Assert.Empty(Assert.Single(head.Faculties).Deans);
        Assert.Equal(fixture.ForeignFacultyId, Assert.Single(foreignDean.Faculties).Id);
        Assert.DoesNotContain(Assert.Single(foreignDean.Faculties).Departments, item => item.Id == fixture.OwnDepartmentId);
        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.NoRole })
        {
            Assert.Empty((await Organization(fixture, role).GetOrganizationAsync(default)).Faculties);
        }
    }

    [Fact]
    public async Task K35_DepartmentHeadManagesOnlyOwnDepartmentUsers()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);

        var visible = (await head.GetUsersAsync(null, default)).Select(item => item.Id).ToHashSet();

        Assert.Contains(fixture.UserId(AccessRole.Responsible), visible);
        Assert.Contains(fixture.NewcomerId, visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.NonStaffInstructor), visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.OtherDepartmentHead), visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.DeanWithoutStaff), visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.DeanWhoIsStaff), visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.ForeignDean), visible);

        var own = await head.UpdateUserAsync(fixture.NewcomerId, UpdateRequest("yeni1", UserRole.Instructor), default);
        Assert.NotNull(own);
        Assert.Null(await head.UpdateUserAsync(fixture.UserId(AccessRole.NonStaffInstructor), UpdateRequest("nonstaff", UserRole.Instructor), default));
        Assert.Null(await head.UpdateUserAsync(fixture.UserId(AccessRole.DeanWhoIsStaff), UpdateRequest("deanstaff", UserRole.Instructor), default));
        Assert.True(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.UserId(AccessRole.DeanWhoIsStaff) && item.Role == ManagementRole.Dean));

        var created = await head.CreateUserAsync(NewUserRequest(UserRole.Instructor, fixture.OwnDepartmentId), default);
        Assert.Equal(fixture.OwnDepartmentId, created.User.DepartmentId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.CreateUserAsync(NewUserRequest(UserRole.Instructor, fixture.OtherDepartmentId), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.CreateUserAsync(NewUserRequest(UserRole.Instructor, fixture.ForeignDepartmentId), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.CreateUserAsync(NewUserRequest(UserRole.Admin, fixture.OwnDepartmentId), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.UpdateUserAsync(fixture.NewcomerId, UpdateRequest("yeni1", UserRole.Admin), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.UpdateUserAsync(fixture.NewcomerId, UpdateRequest("yeni1", UserRole.Instructor, fixture.OtherDepartmentId), default));
        Assert.False(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.NewcomerId));
    }

    [Fact]
    public async Task K35_DeanManagesFacultyUsersIncludingNullDepartmentDeans()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Admin(fixture, AccessRole.DeanWithoutStaff);

        var visible = (await dean.GetUsersAsync(null, default)).Select(item => item.Id).ToHashSet();

        Assert.Contains(fixture.UserId(AccessRole.NonStaffInstructor), visible);
        Assert.Contains(fixture.UserId(AccessRole.OwnDepartmentHead), visible);
        Assert.Contains(fixture.UserId(AccessRole.DeanWithoutStaff), visible);
        Assert.Contains(fixture.UserId(AccessRole.DeanWhoIsStaff), visible);
        Assert.DoesNotContain(fixture.UserId(AccessRole.ForeignDean), visible);
        var created = await dean.CreateUserAsync(NewUserRequest(UserRole.Admin, null), default);
        Assert.Null(created.User.DepartmentId);
        Assert.True(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == created.User.Id && item.Role == ManagementRole.Dean));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.ForeignDean).CreateUserAsync(NewUserRequest(UserRole.Instructor, fixture.OwnDepartmentId), default));
        Assert.Null(await Admin(fixture, AccessRole.ForeignDean).UpdateUserAsync(fixture.NewcomerId, UpdateRequest("yeni1", UserRole.Instructor), default));
    }

    [Fact]
    public async Task Y2_13_DepartmentHeadApprovesPasswordResetForOwnDepartmentOnly()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);
        var own = AddResetRequest(fixture, fixture.NewcomerId);
        var other = AddResetRequest(fixture, fixture.UserId(AccessRole.NonStaffInstructor));
        var dean = AddResetRequest(fixture, fixture.UserId(AccessRole.DeanWhoIsStaff));
        var rejected = AddResetRequest(fixture, fixture.SecondNewcomerId);
        await fixture.Context.SaveChangesAsync();

        var listed = (await head.GetPasswordResetRequestsAsync(null, default)).Select(item => item.Id).ToHashSet();
        Assert.Contains(own, listed);
        Assert.Contains(rejected, listed);
        Assert.DoesNotContain(other, listed);
        Assert.DoesNotContain(dean, listed);

        var approval = await head.ApprovePasswordResetAsync(own, default);
        Assert.Equal("Approved", approval.Request.Status);
        Assert.NotEmpty(approval.TemporaryPassword);
        Assert.NotNull(await head.RejectPasswordResetAsync(rejected, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.ApprovePasswordResetAsync(other, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.RejectPasswordResetAsync(other, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.ApprovePasswordResetAsync(dean, default));
        Assert.Equal(PasswordResetRequestStatus.Pending, (await fixture.Context.PasswordResetRequests.SingleAsync(item => item.Id == other)).Status);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.Responsible).ApprovePasswordResetAsync(other, default));
        Assert.NotNull(await Admin(fixture, AccessRole.DeanWithoutStaff).ApprovePasswordResetAsync(other, default));
    }

    [Fact]
    public async Task T1_05_UserResponseCarriesDepartmentAndManagedScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var auth = new AuthService(fixture.Context, new ConfigurationBuilder().Build());

        var head = await auth.GetCurrentUserAsync(fixture.UserId(AccessRole.OwnDepartmentHead), default);
        var dean = await auth.GetCurrentUserAsync(fixture.UserId(AccessRole.DeanWhoIsStaff), default);
        var none = await auth.GetCurrentUserAsync(fixture.UserId(AccessRole.NoRole), default);

        Assert.Equal(fixture.OwnDepartmentId, head!.DepartmentId);
        Assert.Equal([fixture.OwnDepartmentId], head.ManagedDepartmentIds);
        Assert.Empty(head.ManagedFacultyIds);
        Assert.Equal([fixture.OwnFacultyId], dean!.ManagedFacultyIds);
        Assert.Empty(dean.ManagedDepartmentIds);
        Assert.Equal(AuthLegacy(dean.Roles), dean.Role);
        Assert.Empty(none!.ManagedDepartmentIds);
        Assert.Empty(none.ManagedFacultyIds);
        Assert.Null(none.DepartmentId);
    }

    private static string AuthLegacy(System.Collections.Generic.IReadOnlyCollection<string> roles) => RoleNames.DeriveLegacyRole(roles);

    [Fact]
    public async Task Y8_1_DepartmentHeadCannotManageOtherDepartmentHeadAccountEvenIfRosteredInOwnDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);
        var requestId = AddResetRequest(fixture, fixture.HeadBId);
        await fixture.Context.SaveChangesAsync();
        var before = await fixture.Context.Users.AsNoTracking().SingleAsync(item => item.Id == fixture.HeadBId);

        Assert.False(await fixture.Policy(AccessRole.OwnDepartmentHead).CanManageUserAsync(fixture.HeadBId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.ApprovePasswordResetAsync(requestId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.RejectPasswordResetAsync(requestId, default));
        var request = new UpdateManagedUserRequest { FirstName = "Ele", LastName = "Geçir", Username = "ele@sds.local", Role = UserRole.Admin, IsActive = false };
        Assert.Null(await head.UpdateUserAsync(fixture.HeadBId, request, default));

        var after = await fixture.Context.Users.AsNoTracking().SingleAsync(item => item.Id == fixture.HeadBId);
        Assert.Equal(before.PasswordHash, after.PasswordHash);
        Assert.Equal(before.Username, after.Username);
        Assert.True(after.IsActive);
        Assert.Equal(PasswordResetRequestStatus.Pending, (await fixture.Context.PasswordResetRequests.SingleAsync(item => item.Id == requestId)).Status);
    }

    [Fact]
    public async Task Y8_1_DepartmentHeadCannotManageHeadOfSameDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);
        var requestId = AddResetRequest(fixture, fixture.SecondOwnHeadId);
        await fixture.Context.SaveChangesAsync();

        Assert.False(await fixture.Policy(AccessRole.OwnDepartmentHead).CanManageUserAsync(fixture.SecondOwnHeadId, default));
        Assert.False(await fixture.Policy(AccessRole.OwnDepartmentHead).CanManageUserAsync(fixture.UserId(AccessRole.OwnDepartmentHead), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.ApprovePasswordResetAsync(requestId, default));
        Assert.Null(await head.UpdateUserAsync(fixture.SecondOwnHeadId, UpdateRequest("x", UserRole.Admin), default));
    }

    [Fact]
    public async Task K35_DeanCanManageDepartmentHeadAccount()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Admin(fixture, AccessRole.DeanWithoutStaff);
        var requestId = AddResetRequest(fixture, fixture.HeadBId);
        await fixture.Context.SaveChangesAsync();

        Assert.True(await fixture.Policy(AccessRole.DeanWithoutStaff).CanManageUserAsync(fixture.HeadBId, default));
        Assert.False(await fixture.Policy(AccessRole.ForeignDean).CanManageUserAsync(fixture.HeadBId, default));
        var approval = await dean.ApprovePasswordResetAsync(requestId, default);
        Assert.NotEmpty(approval.TemporaryPassword);
        Assert.NotNull(await dean.UpdateUserAsync(fixture.SecondOwnHeadId, UpdateRequest("basikinci", UserRole.Admin), default));
    }

    [Fact]
    public async Task K35_DepartmentHeadStillManagesPlainUsersOfOwnDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var requestId = AddResetRequest(fixture, fixture.NewcomerId);
        await fixture.Context.SaveChangesAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);

        Assert.True(await fixture.Policy(AccessRole.OwnDepartmentHead).CanManageUserAsync(fixture.NewcomerId, default));
        Assert.NotEmpty((await head.ApprovePasswordResetAsync(requestId, default)).TemporaryPassword);
        Assert.NotNull(await head.UpdateUserAsync(fixture.SecondNewcomerId, UpdateRequest("yeni2", UserRole.Instructor), default));
    }

    [Fact]
    public async Task K35_ManageableUserListExcludesManagementTargetsForDepartmentHead()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.OwnDepartmentHead);

        var ids = (await policy.GetManageableUserIdsAsync(default)).ToHashSet();

        Assert.DoesNotContain(fixture.HeadBId, ids);
        Assert.DoesNotContain(fixture.SecondOwnHeadId, ids);
        Assert.DoesNotContain(fixture.UserId(AccessRole.OwnDepartmentHead), ids);
        Assert.Contains(fixture.NewcomerId, ids);
        foreach (var id in fixture.Context.Users.Select(item => item.Id).ToList()) Assert.Equal(ids.Contains(id), await policy.CanManageUserAsync(id, default));
        var deanIds = (await fixture.Policy(AccessRole.DeanWithoutStaff).GetManageableUserIdsAsync(default)).ToHashSet();
        Assert.Contains(fixture.HeadBId, deanIds);
        Assert.Contains(fixture.SecondOwnHeadId, deanIds);
    }

    [Fact]
    public async Task Y8_1_DepartmentHeadCannotGrantRoles()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = Admin(fixture, AccessRole.OwnDepartmentHead);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.CreateUserAsync(NewUserRequest(UserRole.Admin, fixture.OwnDepartmentId), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => head.UpdateUserAsync(fixture.NewcomerId, UpdateRequest("yeni1", UserRole.Admin), default));
        Assert.False(await fixture.Context.RoleAssignments.AnyAsync(item => item.UserId == fixture.NewcomerId));
    }

    private static CreateManagedUserRequest NewUserRequest(UserRole role, Guid? departmentId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        return new CreateManagedUserRequest { FirstName = "Deneme", LastName = "Kişi", Username = suffix + "@sds.local", Role = role, DepartmentId = departmentId };
    }

    private static UpdateManagedUserRequest UpdateRequest(string name, UserRole role, Guid? departmentId = null)
    {
        return new UpdateManagedUserRequest { FirstName = "Güncel", LastName = "Kişi", Username = name + "@sds.local", Role = role, DepartmentId = departmentId, IsActive = true };
    }

    private static Guid AddResetRequest(AccessFixture fixture, Guid userId)
    {
        var request = new PasswordResetRequest { Id = Guid.NewGuid(), UserId = userId, Status = PasswordResetRequestStatus.Pending, RequestedAt = DateTime.UtcNow };
        fixture.Context.PasswordResetRequests.Add(request);
        return request.Id;
    }
}
