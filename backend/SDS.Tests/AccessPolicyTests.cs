// IAccessPolicy kurallarını (K10, K21, K35, Y6.17, Y8.1, KK2) doğrudan ve servisler üzerinden doğrular.
using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class AccessPolicyTests
{
    [Fact]
    public async Task K10_DeanWithoutStaffCanReadButNotWrite()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.DeanWithoutStaff);

        Assert.True(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.CanEditCourseAsync(fixture.CourseId, default));
        Assert.NotNull(await new ExamService(fixture.Context, policy).GetCourseExamsAsync(fixture.CourseId, default));
        Assert.Null(await new ExamService(fixture.Context, policy).CreateExamAsync(fixture.CourseId, new SDS.Application.Exams.CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = fixture.TemplateId }, default));
    }

    [Fact]
    public async Task K10_DepartmentHeadWithoutStaffCanReadButNotWrite()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.OwnDepartmentHead);

        Assert.True(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.CanEditCourseAsync(fixture.CourseId, default));
    }

    [Fact]
    public async Task K10_DeanWhoIsStaffCanWrite()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.DeanWhoIsStaff);

        Assert.True(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.True(await policy.CanEditCourseAsync(fixture.CourseId, default));
        Assert.NotNull(await new ExamService(fixture.Context, policy).CreateExamAsync(fixture.CourseId, new SDS.Application.Exams.CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = fixture.TemplateId }, default));
    }

    [Fact]
    public async Task Y8_1_DepartmentHeadCannotReadOtherDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.OwnDepartmentHead);

        Assert.True(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.CanReadCourseAsync(fixture.OtherCourseId, default));
        Assert.False(await policy.CanEditCourseAsync(fixture.OtherCourseId, default));
        Assert.DoesNotContain(fixture.OtherCourseId, await policy.GetReadableCourseIdsAsync(default) ?? []);
        Assert.False(await policy.CanCreateCourseAsync(fixture.OtherDepartmentId, default));
    }

    [Fact]
    public async Task Y8_1_InstructorCannotReadCourseWhereNotStaff()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var policy = fixture.Policy(AccessRole.NonStaffInstructor);

        Assert.False(await policy.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await policy.CanEditCourseAsync(fixture.CourseId, default));
        Assert.True(await policy.CanReadCourseAsync(fixture.OtherCourseId, default));
        Assert.True(await policy.CanEditCourseAsync(fixture.OtherCourseId, default));
    }

    [Fact]
    public async Task Y6_17_DeanCannotReadOtherFaculty()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreign = fixture.Policy(AccessRole.ForeignDean);
        var own = fixture.Policy(AccessRole.DeanWithoutStaff);

        Assert.False(await foreign.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await foreign.CanReadCourseAsync(fixture.OtherCourseId, default));
        Assert.False(await foreign.CanCreateCourseAsync(fixture.OwnDepartmentId, default));
        Assert.False(await foreign.CanManageFacultyAsync(fixture.OwnFacultyId, default));
        Assert.False(await foreign.CanManageDepartmentAsync(fixture.OwnDepartmentId, default));
        Assert.Empty(await foreign.GetReadableCourseIdsAsync(default) ?? []);
        Assert.True(await own.CanReadCourseAsync(fixture.OtherCourseId, default));
        Assert.True(await own.CanManageFacultyAsync(fixture.OwnFacultyId, default));
        Assert.True(await own.CanManageDepartmentAsync(fixture.OtherDepartmentId, default));
    }

    [Fact]
    public async Task Y2_27_AssistantCannotManageCourseStaffButResponsibleCan()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        Assert.True(await fixture.Policy(AccessRole.Responsible).CanManageCourseStaffAsync(fixture.CourseId, default));
        Assert.False(await fixture.Policy(AccessRole.Assistant).CanManageCourseStaffAsync(fixture.CourseId, default));
        Assert.True(await fixture.Policy(AccessRole.Assistant).CanEditCourseAsync(fixture.CourseId, default));
    }

    [Fact]
    public async Task K21_DepartmentHeadCreatesCourseOnlyInOwnDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var ownHead = fixture.Policy(AccessRole.OwnDepartmentHead);
        var dean = fixture.Policy(AccessRole.DeanWithoutStaff);

        Assert.True(await ownHead.CanCreateCourseAsync(fixture.OwnDepartmentId, default));
        Assert.False(await ownHead.CanCreateCourseAsync(fixture.OtherDepartmentId, default));
        Assert.False(await dean.CanCreateCourseAsync(fixture.OwnDepartmentId, default));
        Assert.False(await dean.CanCreateCourseAsync(fixture.OtherDepartmentId, default));
        Assert.False(await dean.CanCreateCourseAsync(fixture.ForeignDepartmentId, default));
        Assert.False(await fixture.Policy(AccessRole.SystemAdmin).CanCreateCourseAsync(fixture.OwnDepartmentId, default));
        Assert.False(await fixture.Policy(AccessRole.Responsible).CanCreateCourseAsync(fixture.OwnDepartmentId, default));
    }

    [Fact]
    public async Task K35_ForeignDepartmentStaffAccessesCourseButNotAccountManagement()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreignStaff = await fixture.AddUserAsync("hizmet", fixture.OtherDepartmentId);
        fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = fixture.CourseId, UserId = foreignStaff.Id, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        var asStaff = new AccessPolicy(fixture.Context, new StaleClaimUser(foreignStaff.Id, [RoleNames.Instructor]));
        var ownHead = fixture.Policy(AccessRole.OwnDepartmentHead);
        var otherHead = fixture.Policy(AccessRole.OtherDepartmentHead);

        Assert.True(await asStaff.CanReadCourseAsync(fixture.CourseId, default));
        Assert.True(await asStaff.CanEditCourseAsync(fixture.CourseId, default));
        Assert.False(await ownHead.CanManageUserAsync(foreignStaff.Id, default));
        Assert.True(await otherHead.CanManageUserAsync(foreignStaff.Id, default));
        Assert.True(await ownHead.CanManageUserAsync(fixture.UserId(AccessRole.Responsible), default));
        Assert.False(await otherHead.CanManageUserAsync(fixture.UserId(AccessRole.Responsible), default));
        Assert.True(await fixture.Policy(AccessRole.DeanWithoutStaff).CanManageUserAsync(foreignStaff.Id, default));
        Assert.False(await fixture.Policy(AccessRole.ForeignDean).CanManageUserAsync(foreignStaff.Id, default));
        Assert.False(await asStaff.CanManageUserAsync(fixture.UserId(AccessRole.Responsible), default));
    }

    [Fact]
    public async Task K35_CourseAccessDoesNotGrantAccountManagementToResponsible()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var responsible = fixture.Policy(AccessRole.Responsible);

        Assert.False(await responsible.CanManageUserAsync(fixture.UserId(AccessRole.Assistant), default));
        Assert.False(await responsible.CanManageUserAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task KK2_RemovedAssistantLosesAccessOnNextRequest()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var assistant = fixture.User(AccessRole.Assistant);
        var before = new ExamService(fixture.Context, new AccessPolicy(fixture.Context, assistant));
        Assert.NotNull(await before.GetCourseExamsAsync(fixture.CourseId, default));
        var row = await fixture.Context.CourseStaff.SingleAsync(item => item.CourseId == fixture.CourseId && item.UserId == fixture.UserId(AccessRole.Assistant));
        fixture.Context.CourseStaff.Remove(row);
        await fixture.Context.SaveChangesAsync();

        var after = new ExamService(fixture.Context, new AccessPolicy(fixture.Context, assistant));

        Assert.Contains(RoleNames.Instructor, assistant.Get().Roles);
        Assert.Null(await after.GetCourseExamsAsync(fixture.CourseId, default));
        Assert.Null(await after.GetExamAsync(fixture.ExamId, default));
        Assert.Null(await new AnswerKeyService(fixture.Context, new AccessPolicy(fixture.Context, assistant), new AuditLog(fixture.Context, assistant)).UpdateAsync(fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default));
    }

    [Fact]
    public async Task KK2_RemovedDepartmentHeadAssignmentLosesReadOnNextRequest()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var head = fixture.User(AccessRole.OwnDepartmentHead);
        Assert.True(await new AccessPolicy(fixture.Context, head).CanReadCourseAsync(fixture.CourseId, default));
        var assignment = await fixture.Context.RoleAssignments.SingleAsync(item => item.UserId == fixture.UserId(AccessRole.OwnDepartmentHead));
        fixture.Context.RoleAssignments.Remove(assignment);
        await fixture.Context.SaveChangesAsync();

        Assert.False(await new AccessPolicy(fixture.Context, head).CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await new AccessPolicy(fixture.Context, head).HasManagementScopeAsync(default));
    }

    [Fact]
    public async Task Y2_29_UnauthenticatedAndUnknownCourseAreDenied()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var anonymous = new AccessPolicy(fixture.Context, new AnonymousUser());
        var dean = fixture.Policy(AccessRole.DeanWithoutStaff);

        Assert.False(await anonymous.CanReadCourseAsync(fixture.CourseId, default));
        Assert.False(await anonymous.CanEditCourseAsync(fixture.CourseId, default));
        Assert.False(await anonymous.CanManageCourseStaffAsync(fixture.CourseId, default));
        Assert.False(await anonymous.CanCreateCourseAsync(fixture.OwnDepartmentId, default));
        Assert.Null(await anonymous.GetReadableCourseIdsAsync(default));
        Assert.False(await dean.CanReadCourseAsync(Guid.NewGuid(), default));
        Assert.False(await dean.CanCreateCourseAsync(Guid.NewGuid(), default));
        Assert.False(await dean.CanManageFacultyAsync(Guid.NewGuid(), default));
        Assert.False(await fixture.Policy(AccessRole.NoRole).HasManagementScopeAsync(default));
    }

    private sealed class AnonymousUser : ICurrentUser
    {
        public CurrentUser Get() => new(null, null);
    }
}
