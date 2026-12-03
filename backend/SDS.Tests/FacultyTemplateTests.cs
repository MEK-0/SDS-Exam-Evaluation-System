// T2-05/K36: sistem optik şablonlarının fakülte için salt okunur olduğunu, kopyalanabildiğini ve başka fakülte şablonunun görünmediğini sınar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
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

    [Fact]
    public async Task K36_DeanDefaultOnlyAffectsOwnFacultyAndOthersFallBackToSystem()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreignCourseId = await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var own = await CopyAsync(fixture, AccessRole.DeanWithoutStaff, "Kendi kopya");

        await Templates(fixture, AccessRole.DeanWithoutStaff).SetDefaultAsync(own.Id, default);

        Assert.Equal(own.Id, await DefaultExamTemplateAsync(fixture, fixture.CourseId));
        Assert.Equal(fixture.TemplateId, await DefaultExamTemplateAsync(fixture, foreignCourseId));
        var foreign = await CopyAsync(fixture, AccessRole.ForeignDean, "Yabancı kopya");
        await Templates(fixture, AccessRole.ForeignDean).SetDefaultAsync(foreign.Id, default);
        Assert.Equal(foreign.Id, await DefaultExamTemplateAsync(fixture, foreignCourseId));
        Assert.Equal(own.Id, await DefaultExamTemplateAsync(fixture, fixture.CourseId));
        Assert.True((await fixture.Context.OpticalTemplates.AsNoTracking().SingleAsync(item => item.Id == fixture.TemplateId)).IsDefault);
        var audits = await fixture.Context.AuditEntries.AsNoTracking().Where(item => item.Action == SDS.Application.Security.AuditActions.OpticalTemplateDefaultChanged).ToListAsync();
        Assert.Equal(fixture.OwnFacultyId, audits.Single(item => item.TargetId == own.Id).FacultyId);
        Assert.Equal(fixture.ForeignFacultyId, audits.Single(item => item.TargetId == foreign.Id).FacultyId);
    }

    [Fact]
    public async Task K36_CreatingDefaultTemplateDoesNotAffectOtherFaculty()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreignCourseId = await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var request = Layout("Kendi varsayılan");
        request.IsDefault = true;

        var created = await Templates(fixture, AccessRole.DeanWithoutStaff).CreateAsync(request, default);

        Assert.True(created.IsDefault);
        Assert.Equal(created.Id, await DefaultExamTemplateAsync(fixture, fixture.CourseId));
        Assert.Equal(fixture.TemplateId, await DefaultExamTemplateAsync(fixture, foreignCourseId));
    }

    [Fact]
    public async Task K36_SystemTemplateDefaultFlagCannotBeChanged()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SeedSystemDefaultAndForeignCourseAsync(fixture);
        TestOpticalTemplates.AddVersion(fixture.Context);
        await fixture.Context.SaveChangesAsync();
        var otherSystemId = await fixture.Context.OpticalTemplates.AsNoTracking().Where(item => item.FacultyId == null && !item.IsDefault).Select(item => item.Id).SingleAsync();

        foreach (var role in new[] { AccessRole.DeanWithoutStaff, AccessRole.ForeignDean })
        {
            foreach (var templateId in new[] { fixture.TemplateId, otherSystemId })
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Templates(fixture, role).SetDefaultAsync(templateId, default));
                Assert.Contains("Sistem", error.Message);
            }
        }

        var flags = await fixture.Context.OpticalTemplates.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.IsDefault);
        Assert.True(flags[fixture.TemplateId]);
        Assert.False(flags[otherSystemId]);
    }

    [Fact]
    public async Task K36_ListShowsEffectiveDefaultForFacultyContext()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreignCourseId = await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var own = await CopyAsync(fixture, AccessRole.DeanWithoutStaff, "Kendi kopya");
        await Templates(fixture, AccessRole.DeanWithoutStaff).SetDefaultAsync(own.Id, default);
        var responsible = Templates(fixture, AccessRole.Responsible);

        var ownList = await responsible.GetForCourseAsync(fixture.CourseId, default);
        var foreignList = await responsible.GetForCourseAsync(foreignCourseId, default);
        var ownDeanList = await Templates(fixture, AccessRole.DeanWithoutStaff).GetAllAsync(default);
        var foreignDeanList = await Templates(fixture, AccessRole.ForeignDean).GetAllAsync(default);

        Assert.Equal(own.Id, ownList!.Single(item => item.IsDefault).Id);
        Assert.Equal(fixture.TemplateId, foreignList!.Single(item => item.IsDefault).Id);
        Assert.Equal(own.Id, ownDeanList.Single(item => item.IsDefault).Id);
        Assert.Equal(fixture.TemplateId, foreignDeanList.Single(item => item.IsDefault).Id);
    }

    [Fact]
    public async Task K36_OpticalFormSettingsNeverTouchOtherFacultyDefault()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var own = await CopyAsync(fixture, AccessRole.DeanWithoutStaff, "Kendi kopya");
        await Templates(fixture, AccessRole.DeanWithoutStaff).SetDefaultAsync(own.Id, default);
        var request = new UpdateOpticalSystemSettingsRequest { StudentNumberStart = 0, StudentNumberLength = 7, BookletTypeStart = 7, BookletTypeLength = 1, AnswersStart = 8, AnswersLength = 12, EncodingName = "utf-8" };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(fixture, AccessRole.ForeignDean).UpdateOpticalSettingsAsync(request, default));

        Assert.Equal(fixture.TemplateId, (await Admin(fixture, AccessRole.ForeignDean).GetOpticalSettingsAsync(default)).Id);
        Assert.Equal(1, await fixture.Context.OpticalTemplateVersions.CountAsync(item => item.OpticalTemplateId == own.Id));
        var foreign = await CopyAsync(fixture, AccessRole.ForeignDean, "Yabancı kopya");
        await Templates(fixture, AccessRole.ForeignDean).SetDefaultAsync(foreign.Id, default);
        Assert.Equal(foreign.Id, (await Admin(fixture, AccessRole.ForeignDean).UpdateOpticalSettingsAsync(request, default)).Id);
        Assert.Equal(own.Id, (await Admin(fixture, AccessRole.DeanWithoutStaff).GetOpticalSettingsAsync(default)).Id);
        Assert.Equal(1, await fixture.Context.OpticalTemplateVersions.CountAsync(item => item.OpticalTemplateId == own.Id));
    }

    [Fact]
    public async Task K36_DeanCanReturnToSystemDefault()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var own = await CopyAsync(fixture, AccessRole.DeanWithoutStaff, "Kendi kopya");
        var dean = Templates(fixture, AccessRole.DeanWithoutStaff);
        await dean.SetDefaultAsync(own.Id, default);

        var cleared = await dean.ClearDefaultAsync(own.Id, default);

        Assert.False(cleared!.IsDefault);
        Assert.Equal(fixture.TemplateId, await DefaultExamTemplateAsync(fixture, fixture.CourseId));
        Assert.True((await fixture.Context.OpticalTemplates.AsNoTracking().SingleAsync(item => item.Id == fixture.TemplateId)).IsDefault);
        var audit = await fixture.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == SDS.Application.Security.AuditActions.OpticalTemplateDefaultChanged && item.NewValue == "IsDefault=false");
        Assert.Equal(fixture.OwnFacultyId, audit.FacultyId);
        Assert.Equal(own.Id, audit.TargetId);
        var count = await fixture.Context.AuditEntries.CountAsync();
        await dean.ClearDefaultAsync(own.Id, default);
        Assert.Equal(count, await fixture.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task K36_OnlyOwnFacultyDeanCanReturnToSystemDefault()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await SeedSystemDefaultAndForeignCourseAsync(fixture);
        var own = await CopyAsync(fixture, AccessRole.DeanWithoutStaff, "Kendi kopya");
        await Templates(fixture, AccessRole.DeanWithoutStaff).SetDefaultAsync(own.Id, default);

        Assert.Null(await Templates(fixture, AccessRole.ForeignDean).ClearDefaultAsync(own.Id, default));
        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.OwnDepartmentHead, AccessRole.NoRole })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Templates(fixture, role).ClearDefaultAsync(own.Id, default));
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => Templates(fixture, AccessRole.DeanWithoutStaff).ClearDefaultAsync(fixture.TemplateId, default));

        Assert.True((await fixture.Context.OpticalTemplates.AsNoTracking().SingleAsync(item => item.Id == own.Id)).IsDefault);
        Assert.True((await fixture.Context.OpticalTemplates.AsNoTracking().SingleAsync(item => item.Id == fixture.TemplateId)).IsDefault);
    }

    private static async Task<Guid> SeedSystemDefaultAndForeignCourseAsync(AccessFixture fixture)
    {
        var system = await fixture.Context.OpticalTemplates.SingleAsync(item => item.Id == fixture.TemplateId);
        system.IsDefault = true;
        var course = new Course { Id = Guid.NewGuid(), Code = "YBN101", Name = "Yabancı ders", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.ForeignDepartmentId, TermId = fixture.TermId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }.WithCatalog();
        fixture.Context.Courses.Add(course);
        fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = course.Id, UserId = fixture.UserId(AccessRole.Responsible), Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        return course.Id;
    }

    private static async Task<OpticalTemplateResponse> CopyAsync(AccessFixture fixture, AccessRole role, string name)
    {
        return (await Templates(fixture, role).CopyAsync(fixture.TemplateId, new CopyOpticalTemplateRequest { Name = name }, default))!;
    }

    private static async Task<Guid> DefaultExamTemplateAsync(AccessFixture fixture, Guid courseId)
    {
        var exams = new ExamService(fixture.Context, fixture.Policy(AccessRole.Responsible));
        var exam = await exams.CreateExamAsync(courseId, new CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice }, default);
        return exam!.OpticalTemplateId;
    }

    private static AdminService Admin(AccessFixture fixture, AccessRole role)
    {
        return new AdminService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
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
