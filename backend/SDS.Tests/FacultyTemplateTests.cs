// T2-05/K36: sistem optik şablonlarının fakülte için salt okunur olduğunu, kopyalanabildiğini ve başka fakülte şablonunun görünmediğini sınar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Exams;
using SDS.Application.OpticalTemplates;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class FacultyTemplateTests
{
    [Fact]
    public async Task T2_OpticalTemplateSystemDefaultIsReadOnlyForFaculty()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var dean = Templates(fixture, AccessRole.DeanWithoutStaff);

        var denied = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => dean.UpdateAsync(fixture.TemplateId, Layout("Sistem şablonu"), default));
        Assert.Contains("kopyalayın", denied.Message);
        Assert.Equal(1, await fixture.Context.OpticalTemplateVersions.CountAsync(item => item.OpticalTemplateId == fixture.TemplateId));

        var copy = await dean.CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest(), default);

        Assert.NotNull(copy);
        Assert.Equal(fixture.OwnFacultyId, copy.FacultyId);
        Assert.False(copy.IsSystem);
        Assert.False(copy.IsDefault);
        Assert.Equal(1, copy.VersionCount);
        var source = await fixture.Context.OpticalTemplateVersions.AsNoTracking().SingleAsync(item => item.OpticalTemplateId == fixture.TemplateId);
        Assert.Equal(source.StudentNumberLength, copy.CurrentVersion.StudentNumberLength);
        Assert.Equal(source.AnswersStart, copy.CurrentVersion.AnswersStart);
        var updated = await dean.UpdateAsync(copy.Id, Layout(copy.Name), default);
        Assert.Equal(2, updated!.CurrentVersion.VersionNo);
        Assert.Equal(1, await fixture.Context.OpticalTemplateVersions.CountAsync(item => item.OpticalTemplateId == fixture.TemplateId));
        var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(() => dean.CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = copy.Name }, default));
        Assert.Contains("zaten kayıtlı", duplicate.Message);
        var audit = await fixture.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == SDS.Application.Security.AuditActions.OpticalTemplateCopied);
        Assert.Equal(fixture.OwnFacultyId, audit.FacultyId);
        Assert.Equal(copy.Id, audit.TargetId);
    }

    [Fact]
    public async Task T2_OpticalTemplateOtherFacultyIsInvisible()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var ownCopy = (await Templates(fixture, AccessRole.DeanWithoutStaff).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Kendi kopya" }, default))!;
        var foreign = Templates(fixture, AccessRole.ForeignDean);
        var foreignCopy = (await foreign.CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Yabancı kopya" }, default))!;
        Assert.Equal(fixture.ForeignFacultyId, foreignCopy.FacultyId);

        var foreignList = await foreign.GetAllAsync(default);
        Assert.Contains(foreignList, item => item.Id == fixture.TemplateId);
        Assert.Contains(foreignList, item => item.Id == foreignCopy.Id);
        Assert.DoesNotContain(foreignList, item => item.Id == ownCopy.Id);
        var roleless = await Templates(fixture, AccessRole.NoRole).GetAllAsync(default);
        Assert.Single(roleless);
        Assert.Equal(fixture.TemplateId, roleless.Single().Id);

        Assert.Null(await foreign.GetVersionsAsync(ownCopy.Id, default));
        Assert.Null(await foreign.CopyAsync(ownCopy.Id, new CopyOpticalTemplateRequest { Name = "Çalıntı" }, default));
        Assert.Null(await foreign.UpdateAsync(ownCopy.Id, Layout(ownCopy.Name), default));
        Assert.Null(await foreign.SetDefaultAsync(ownCopy.Id, default));
        Assert.NotNull(await Templates(fixture, AccessRole.DeanWithoutStaff).GetVersionsAsync(ownCopy.Id, default));
    }

    [Fact]
    public async Task T2_ExamCanOnlyUseOwnFacultyOrSystemTemplates()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var ownCopy = (await Templates(fixture, AccessRole.DeanWithoutStaff).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Kendi kopya" }, default))!;
        var foreignCopy = (await Templates(fixture, AccessRole.ForeignDean).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Yabancı kopya" }, default))!;
        var exams = new ExamService(fixture.Context, fixture.Policy(AccessRole.Responsible));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => exams.CreateExamAsync(fixture.CourseId, NewExam(foreignCopy.Id), default));
        Assert.NotNull(await exams.CreateExamAsync(fixture.CourseId, NewExam(ownCopy.Id), default));
        Assert.NotNull(await exams.CreateExamAsync(fixture.CourseId, NewExam(fixture.TemplateId), default));

        var import = await fixture.Context.ExamImports.SingleAsync(item => item.ExamId == fixture.ExamId);
        import.OpticalFileName = string.Empty;
        await fixture.Context.SaveChangesAsync();
        var responsible = Templates(fixture, AccessRole.Responsible);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => responsible.BindToExamAsync(fixture.ExamId, foreignCopy.Id, default));
        Assert.NotNull(await responsible.BindToExamAsync(fixture.ExamId, ownCopy.Id, default));
    }

    [Fact]
    public async Task T2_OpticalTemplateCopyRequiresDean()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.OwnDepartmentHead, AccessRole.NoRole })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Templates(fixture, role).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Kopya " + role }, default));
        }
        Assert.Equal(1, await fixture.Context.OpticalTemplates.CountAsync());
    }

    private static OpticalTemplateService Templates(AccessFixture fixture, AccessRole role)
    {
        return new OpticalTemplateService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
    }

    private static CreateExamRequest NewExam(Guid templateId)
    {
        return new CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = templateId };
    }

    private static SaveOpticalTemplateRequest Layout(string name)
    {
        return new SaveOpticalTemplateRequest { Name = name, StudentNumberStart = 0, StudentNumberLength = 8, BookletTypeStart = 8, BookletTypeLength = 1, AnswersStart = 9, AnswersLength = 20 };
    }
}
