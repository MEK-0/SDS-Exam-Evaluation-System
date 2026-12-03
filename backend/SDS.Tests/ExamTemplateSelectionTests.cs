// T2-05 AC6: sınav için şablon listesinin dersin fakültesi ve sistem şablonlarıyla sınırlandığını ve ders erişimi istediğini sınar.
using System;
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.OpticalTemplates;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ExamTemplateSelectionTests
{
    [Fact]
    public async Task T2_05_AC6_CourseTemplateListExcludesOtherFacultyForMultiFacultyUser()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var ownCopy = (await Templates(fixture, AccessRole.DeanWithoutStaff).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Kendi kopya" }, default))!;
        var foreignCopy = (await Templates(fixture, AccessRole.ForeignDean).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Yabancı kopya" }, default))!;
        var responsibleId = fixture.User(AccessRole.Responsible).Get().Id!.Value;
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = responsibleId, Role = ManagementRole.Dean, FacultyId = fixture.ForeignFacultyId });
        await fixture.Context.SaveChangesAsync();
        var service = Templates(fixture, AccessRole.Responsible);
        Assert.Contains(await service.GetAllAsync(default), item => item.Id == foreignCopy.Id);

        var forCourse = await service.GetForCourseAsync(fixture.CourseId, default);

        Assert.Equal(new[] { fixture.TemplateId, ownCopy.Id }.OrderBy(item => item), forCourse!.Select(item => item.Id).OrderBy(item => item));
    }

    [Theory]
    [InlineData(AccessRole.NoRole)]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.OtherDepartmentHead)]
    [InlineData(AccessRole.ForeignDean)]
    public async Task T2_05_AC6_CourseTemplateListRequiresCourseAccess(AccessRole role)
    {
        await using var fixture = await AccessFixture.CreateAsync();

        Assert.Null(await Templates(fixture, role).GetForCourseAsync(fixture.CourseId, default));
    }

    [Fact]
    public async Task T2_05_AC6_CourseTemplateListIsAvailableToCourseStaff()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var templates = await Templates(fixture, AccessRole.Assistant).GetForCourseAsync(fixture.CourseId, default);

        Assert.Equal(fixture.TemplateId, Assert.Single(templates!).Id);
    }

    private static OpticalTemplateService Templates(AccessFixture fixture, AccessRole role)
    {
        return new OpticalTemplateService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
    }
}
