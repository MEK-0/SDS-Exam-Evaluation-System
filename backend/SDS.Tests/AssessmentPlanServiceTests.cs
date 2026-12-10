// T5a-04: değerlendirme planının doğrulama, sürümleme, yetki, sabitleme, göç, Excel ve optik uyarı davranışını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SDS.Application.Exams;
using SDS.Application.Imports;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence.Migrations;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.AssessmentPlanFixture;

namespace SDS.Tests;

public sealed class AssessmentPlanServiceTests
{
    private const string One = "111111111";

    [Theory]
    [InlineData(40, 59, "Neden")]
    [InlineData(40, 61, "Neden")]
    [InlineData(33.333, 66.667, "Neden")]
    [InlineData(-10, 110, "Neden")]
    [InlineData(40, 60, "  ")]
    public async Task Y3_25_PlanMustTotalHundred(double midterm, double final, string reason)
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var request = Plan(midterm: (decimal)midterm, final: (decimal)final);
        request.Reason = reason;

        await Assert.ThrowsAsync<ArgumentException>(() => Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, request, default));

        Assert.Equal(0, await setup.Context.CourseAssessmentPlanVersions.CountAsync());
        Assert.Equal(0, await setup.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task Y3_25_PlanChangesAreImmutableVersionsWithReasonAndAudit()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(midterm: 40, final: 60));
        await SavePlanAsync(setup, Plan(midterm: 40, final: 60));
        var response = await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Plan(midterm: 30, final: 70), default);

        Assert.Equal(2, response!.VersionNo);
        Assert.False(response.IsDefault);
        Assert.True(response.CanEdit);
        Assert.Equal([2, 1], response.Versions.Select(item => item.VersionNo));
        Assert.All(response.Versions, item => Assert.Equal("Ders izlencesi", item.Reason));
        var entries = await setup.Context.AuditEntries.AsNoTracking().Where(item => item.Action == AuditActions.AssessmentPlanChanged).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, item => Assert.Equal(setup.CourseId, item.CourseId));
        Assert.All(entries, item => Assert.Equal("Ders izlencesi", item.Reason));

        var first = await setup.Context.CourseAssessmentPlanVersions.SingleAsync(item => item.VersionNo == 1);
        Assert.Equal(40m, first.MidtermWeight);
        first.MidtermWeight = 10;
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Context.SaveChangesAsync());
    }

    [Theory]
    [InlineData(AccessRole.Assistant)]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.OtherDepartmentHead)]
    [InlineData(AccessRole.ForeignDean)]
    [InlineData(AccessRole.NoRole)]
    public async Task Y3_25_UnrelatedInstructorCannotChangePlan(AccessRole role)
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var response = await CoursesAs(fixture, role).SaveAssessmentPlanAsync(fixture.CourseId, Plan(final: 100), default);

        Assert.Null(response);
        Assert.Equal(0, await fixture.Context.CourseAssessmentPlanVersions.CountAsync());
    }

    [Fact]
    public async Task Y3_25_AssistantCannotChangePlan()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var visible = await CoursesAs(fixture, AccessRole.Assistant).GetAssessmentPlanAsync(fixture.CourseId, default);
        var saved = await CoursesAs(fixture, AccessRole.Assistant).SaveAssessmentPlanAsync(fixture.CourseId, Plan(final: 100), default);

        Assert.False(visible!.CanEdit);
        Assert.Null(saved);
        Assert.Equal(0, await fixture.Context.CourseAssessmentPlanVersions.CountAsync());
    }

    [Fact]
    public async Task K42_ResponsibleCanChangePlan()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var response = await CoursesAs(fixture, AccessRole.Responsible).SaveAssessmentPlanAsync(fixture.CourseId, Plan(final: 100), default);

        Assert.Equal(1, response!.VersionNo);
    }

    [Theory]
    [InlineData(AccessRole.OwnDepartmentHead)]
    [InlineData(AccessRole.DeanWithoutStaff)]
    [InlineData(AccessRole.SystemAdmin)]
    public async Task ROL_ManagementCannotChangePlanAndSeesItReadOnly(AccessRole role)
    {
        await using var fixture = await AccessFixture.CreateAsync();

        Assert.Null(await CoursesAs(fixture, role).SaveAssessmentPlanAsync(fixture.CourseId, Plan(final: 100), default));
        if (role != AccessRole.SystemAdmin) Assert.False((await CoursesAs(fixture, role).GetAssessmentPlanAsync(fixture.CourseId, default))!.CanEdit);
        Assert.Equal(0, await fixture.Context.CourseAssessmentPlanVersions.CountAsync());
    }

    [Fact]
    public async Task KK7_Y6_12_FrozenTermIgnoresNewPlan()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(midterm: 30, final: 50, project: 20));
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 70));
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 2, new Entry(One, 90));
        var live = await setup.TermReport.GetAsync(setup.CourseId, default);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Plan(final: 100), default));
        var locked = await Courses(setup).GetAssessmentPlanAsync(setup.CourseId, default);
        Assert.True(locked!.IsLocked);
        Assert.Equal(TermStatus.Closed, locked.TermStatus);
        Assert.False(locked.CanEdit);
        setup.Context.CourseAssessmentPlanVersions.Add(new CourseAssessmentPlanVersion { Id = Guid.NewGuid(), CourseId = setup.CourseId, VersionNo = 2, FinalWeight = 100, Reason = "Doğrudan eklenen sürüm", CreatedAt = DateTime.UtcNow });
        await setup.Context.SaveChangesAsync();

        var frozen = await setup.TermReport.GetAsync(setup.CourseId, default);

        Assert.True(frozen!.IsFrozen);
        Assert.Equal(live!.Students, frozen.Students);
        Assert.Equal(live.Components, frozen.Components);
        Assert.Equal(71m, frozen.Students.Single().WeightedScore);
        Assert.Equal(0, frozen.Summary.NeverAttendedStudents);
        var row = await setup.Context.TermResults.AsNoTracking().SingleAsync();
        Assert.Equal(20m, row.ProjectWeight);
        Assert.Equal(90m, row.ProjectScore);
        Assert.NotNull(row.AssessmentPlanVersionId);
    }

    [Fact]
    public async Task KK7_Y6_12_LegacyFrozenRowReadsUnchanged()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        setup.Context.TermResults.Add(new TermResult { Id = Guid.NewGuid(), CourseId = setup.CourseId, TermId = setup.TermId, StudentNumber = One, StudentName = "Eski Kayıt", MidtermScore = 40, FinalScore = 80, EffectiveExamScore = 80, WeightedScore = 64, LetterGrade = "CC", MidtermWeight = 40, FinalWeight = 60, FinalizedAt = DateTime.UtcNow });
        await setup.Context.SaveChangesAsync();
        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Archived);

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);

        var student = Assert.Single(report!.Students);
        Assert.Equal((40m, 80m, 64m, "CC"), (student.MidtermScore!.Value, student.FinalScore!.Value, student.WeightedScore!.Value, student.LetterGrade));
        Assert.Equal([ExamType.Midterm, ExamType.Final], report.Components!.Select(item => item.Component));
        Assert.Null(report.Summary.NeverAttendedStudents);
        Assert.True((await Courses(setup).GetCourseAsync(setup.CourseId, default))!.TermEvaluationAvailable);
    }

    [Fact]
    public void KK7_Y6_12_PlanMigrationOnlyAddsAndNeverRewritesData()
    {
        var operations = new AddCourseAssessmentPlans().UpOperations;

        Assert.All(operations, item => Assert.True(item is AddColumnOperation or CreateTableOperation or CreateIndexOperation));
        Assert.All(operations.OfType<AddColumnOperation>(), item => Assert.True(item.IsNullable || Equals(item.DefaultValue, 0m)));
        Assert.All(operations.OfType<CreateIndexOperation>(), item => Assert.Equal("CourseAssessmentPlanVersions", item.Table));
    }

    [Fact]
    public async Task Y5_21_ExportShowsWeightedComponentsAndNeverAttended()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 80, quiz: 20));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 70), Entry.Absent("222222222"));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, new Entry(One, 90), Entry.Absent("222222222"));

        var bytes = await setup.TermReport.ExportAsync(setup.CourseId, default);

        using var workbook = new XLWorkbook(new MemoryStream(bytes!));
        var sheet = workbook.Worksheet(1);
        var headers = sheet.Row(17).CellsUsed().Select(cell => cell.GetString()).ToList();
        Assert.Equal(["Öğrenci No", "Ad Soyad", "Final (%80)", "Büt.", "Geçerli Sınav", "Kısa Sınav (%20)", "Ağ. Ort.", "Harf"], headers);
        Assert.Equal(74m, sheet.Cell(18, 7).GetValue<decimal>());
        Assert.Equal(2, ValueBeside(sheet, "Değerlendirilen"));
        Assert.Equal(1, ValueBeside(sheet, "Hiçbir Sınava Girmeyen"));
    }

    [Theory]
    [InlineData(ExamType.Project, 0)]
    [InlineData(ExamType.Homework, 0)]
    [InlineData(ExamType.Practice, 0)]
    [InlineData(ExamType.Quiz, 0)]
    [InlineData(ExamType.Midterm, 1)]
    public async Task K41_NewExamTypesSkipOpticalTypeWarning(ExamType type, int expectedWarnings)
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var versionId = TestOpticalTemplates.AddVersion(setup.Context, studentNumberLength: 8, bookletTypeStart: 8, answersStart: 9, answersLength: 4);
        var version = setup.Context.OpticalTemplateVersions.Local.Single(item => item.Id == versionId);
        version.ExamTypeStart = 13;
        version.ExamTypeLength = 1;
        await setup.Context.SaveChangesAsync();
        var access = new AccessPolicy(setup.Context, setup.Dean);
        var exam = await new ExamService(setup.Context, access).CreateExamAsync(setup.CourseId, new CreateExamRequest { ExamType = type, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = version.OpticalTemplateId }, default);
        var imports = new StudentDataImportService(setup.Context, access, new OpticalFileParser(), new ClassListParser(), new AuditLog(setup.Context, setup.Dean));
        await using var optical = new MemoryStream(Encoding.UTF8.GetBytes("10000001AAAAA9\n"));
        using var classList = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Sayfa");
            sheet.Cell(1, 1).Value = "OGRENCINO";
            sheet.Cell(1, 2).Value = "ADSOYAD";
            sheet.Cell(2, 1).Value = "10000001";
            sheet.Cell(2, 2).Value = "Kurgu Öğrenci";
            workbook.SaveAs(classList);
        }
        classList.Position = 0;

        var preview = await imports.ImportAsync(exam!.Id, optical, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default);

        Assert.Equal(1, preview.ValidOpticalRecordCount);
        Assert.Equal(expectedWarnings, preview.Warnings.Count);
    }

    private static int ValueBeside(IXLWorksheet sheet, string label)
    {
        return sheet.CellsUsed().Single(cell => cell.GetString() == label).CellRight().GetValue<int>();
    }

    private static CourseService CoursesAs(AccessFixture fixture, AccessRole role)
    {
        return new CourseService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
    }
}
