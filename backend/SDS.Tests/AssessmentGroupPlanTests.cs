// Vize/final grup yapılı değerlendirme planının doğrulamasını, etkin ağırlıklarını, grup puanlarını, sürüm davranışını ve dışa aktarımını doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AssessmentPlans;
using SDS.Application.Organization;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using Xunit;
using static SDS.Tests.AssessmentPlanFixture;

namespace SDS.Tests;

public sealed class AssessmentGroupPlanTests
{
    private const string One = "400000001";

    private static AssessmentGroupsRequest Example()
    {
        return new AssessmentGroupsRequest
        {
            MidtermGroupWeight = 40,
            FinalGroupWeight = 60,
            MidtermExamWeight = 70,
            FinalExamWeight = 80,
            Components =
            [
                new() { Component = ExamType.Quiz, Group = AssessmentGroup.Midterm, Weight = 20 },
                new() { Component = ExamType.Homework, Group = AssessmentGroup.Midterm, Weight = 10 },
                new() { Component = ExamType.Project, Group = AssessmentGroup.Final, Weight = 20 }
            ]
        };
    }

    private static SaveAssessmentPlanRequest Grouped(AssessmentGroupsRequest groups, PlanMakeUpRule makeUp = PlanMakeUpRule.FacultyRule)
    {
        return new SaveAssessmentPlanRequest { Groups = groups, MakeUpRule = makeUp, Reason = "Ders izlencesi" };
    }

    private static AssessmentGroupsRequest Simple(int midtermGroup, int finalGroup, int midtermExam, int finalExam)
    {
        return new AssessmentGroupsRequest { MidtermGroupWeight = midtermGroup, FinalGroupWeight = finalGroup, MidtermExamWeight = midtermExam, FinalExamWeight = finalExam };
    }

    [Fact]
    public void IP8_EffectiveWeightsFollowGroupTimesSubWeightExample()
    {
        var weights = AssessmentGroupPlan.Create(Example()).ToWeights();

        Assert.Equal(28m, weights.Midterm);
        Assert.Equal(8m, weights.Quiz);
        Assert.Equal(4m, weights.Homework);
        Assert.Equal(48m, weights.Final);
        Assert.Equal(12m, weights.Project);
        Assert.Equal(0m, weights.Practice);
        Assert.Equal(100m, weights.Total);
    }

    [Fact]
    public void IP8_ZeroWeightGroupMakesSingleFinalCourseAndIgnoresInnerTotal()
    {
        var request = Simple(0, 100, 55, 100);
        request.Components = [new() { Component = ExamType.Quiz, Group = AssessmentGroup.Midterm, Weight = 17 }];

        var plan = AssessmentGroupPlan.Create(request);
        var weights = plan.ToWeights();

        Assert.Equal(0m, weights.Midterm);
        Assert.Equal(0m, weights.Quiz);
        Assert.Equal(100m, weights.Final);
        Assert.All(plan.Members.Where(item => item.Group == AssessmentGroup.Midterm), item => Assert.Equal(0, item.SubWeight));
        Assert.Empty(weights.MissingComponents([ExamType.Final], false));
        Assert.Equal([ExamType.Final], weights.Weighted);
    }

    [Fact]
    public void IP8_ZeroExamSubWeightMakesProjectWeightedCourse()
    {
        var request = Simple(40, 60, 100, 0);
        request.Components = [new() { Component = ExamType.Project, Group = AssessmentGroup.Final, Weight = 100 }];

        var weights = AssessmentGroupPlan.Create(request).ToWeights();

        Assert.Equal(40m, weights.Midterm);
        Assert.Equal(0m, weights.Final);
        Assert.Equal(60m, weights.Project);
        Assert.Equal([ExamType.Project], weights.MissingComponents([ExamType.Midterm], false));
        Assert.Empty(weights.MissingComponents([ExamType.Midterm], true));
        Assert.Empty(weights.MissingComponents([ExamType.Midterm, ExamType.Project], false));
    }

    [Fact]
    public void IP8_EffectiveWeightsFitExistingColumnPrecision()
    {
        var fits = Enumerable.Range(0, 101).All(group => Enumerable.Range(0, 101).All(sub => decimal.Round(group * (decimal)sub / 100, 2) == group * (decimal)sub / 100 && group * (decimal)sub / 100 <= 100));

        Assert.True(fits);
    }

    [Theory]
    [InlineData(40, 50, 100, 100)]
    [InlineData(40, 60, 90, 100)]
    [InlineData(40, 60, 100, 110)]
    [InlineData(-10, 110, 100, 100)]
    public void IP8_InvalidGroupOrInnerTotalIsRejected(int midtermGroup, int finalGroup, int midtermExam, int finalExam)
    {
        Assert.Throws<ArgumentException>(() => AssessmentGroupPlan.Create(Simple(midtermGroup, finalGroup, midtermExam, finalExam)));
    }

    [Fact]
    public void IP8_ComponentInTwoGroupsOrWrongComponentIsRejected()
    {
        var twice = Example();
        twice.Components.Add(new() { Component = ExamType.Quiz, Group = AssessmentGroup.Final, Weight = 0 });
        var exam = Example();
        exam.Components.Add(new() { Component = ExamType.Midterm, Group = AssessmentGroup.Final, Weight = 0 });

        Assert.Throws<ArgumentException>(() => AssessmentGroupPlan.Create(twice));
        Assert.Throws<ArgumentException>(() => AssessmentGroupPlan.Create(exam));
    }

    [Fact]
    public async Task IP8_InvalidGroupedPlanIsRejectedAndNothingIsStored()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var broken = Example();
        broken.Components.RemoveAt(2);

        await Assert.ThrowsAsync<ArgumentException>(() => Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(broken), default));

        Assert.Equal(0, await setup.Context.CourseAssessmentPlanVersions.CountAsync());
        Assert.Equal(0, await setup.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task IP8_GroupedPlanStoresGroupsAndEffectiveFlatWeightsAndLegacyStaysLegacy()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(midterm: 40, final: 60));
        var legacy = await Courses(setup).GetAssessmentPlanAsync(setup.CourseId, default);

        var response = await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(Example()), default);

        Assert.True(legacy!.IsLegacy);
        Assert.Null(legacy.Groups);
        Assert.False(response!.IsLegacy);
        Assert.Equal(2, response.VersionNo);
        Assert.Equal(40, response.Groups!.MidtermGroupWeight);
        Assert.Equal(28m, response.MidtermWeight);
        Assert.Equal(12m, response.ProjectWeight);
        Assert.Equal(8m, response.Groups.Members.Single(item => item.Component == ExamType.Quiz).EffectiveWeight);
        Assert.Null(response.Versions.Single(item => item.VersionNo == 1).Groups);
        Assert.NotNull(response.Versions.Single(item => item.VersionNo == 2).Groups);
        var old = await setup.Context.CourseAssessmentPlanVersions.AsNoTracking().SingleAsync(item => item.VersionNo == 1);
        Assert.Null(old.MidtermGroupWeight);
        Assert.Equal(40m, old.MidtermWeight);
        var audit = await setup.Context.AuditEntries.AsNoTracking().OrderByDescending(item => item.CreatedAt).FirstAsync();
        Assert.Contains("Groups=Midterm:40", audit.NewValue);
    }

    [Fact]
    public async Task IP8_LegacyFlatPlanKeepsProducingTheSameTermScoreAsEqualGroupedPlan()
    {
        await using var flat = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(flat, Plan(midterm: 40, final: 60));
        await AddExamAsync(flat, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(flat, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 80));
        await using var grouped = await TermPolicyFixture.CreateAsync();
        await Courses(grouped).SaveAssessmentPlanAsync(grouped.CourseId, Grouped(Simple(40, 60, 100, 100)), default);
        await AddExamAsync(grouped, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(grouped, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 80));

        var legacyRow = await StudentAsync(flat, One);
        var groupedRow = await StudentAsync(grouped, One);
        var legacyReport = await flat.TermReport.GetAsync(flat.CourseId, default);

        Assert.Equal(72m, legacyRow.WeightedScore);
        Assert.Equal(legacyRow.WeightedScore, groupedRow.WeightedScore);
        Assert.Null(legacyRow.MidtermGroupScore);
        Assert.Null(legacyReport!.Groups);
        Assert.Equal(60m, groupedRow.MidtermGroupScore);
        Assert.Equal(80m, groupedRow.FinalGroupScore);
    }

    [Fact]
    public async Task IP8_GroupScoresWeightedSumEqualsWeightedAverageWithMakeUpApplied()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(Example(), PlanMakeUpRule.ReplacesFinal), default);
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 61));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 0, new Entry(One, 77));
        await AddExamAsync(setup, ExamType.Homework, ExamStatus.Completed, 0, new Entry(One, 53));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 50));
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Completed, 2, new Entry(One, 90));
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 2, new Entry(One, 70));

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);
        var student = report!.Students.Single();

        Assert.Equal(90m, student.EffectiveExamScore);
        Assert.Equal(50m, student.FinalScore);
        Assert.Equal(70m, student.ProjectScore);
        Assert.Equal(86m, student.FinalGroupScore);
        Assert.Equal(new TermGroupInfo(40, 60), report.Groups);
        var combined = (student.MidtermGroupScore!.Value * 40 + student.FinalGroupScore!.Value * 60) / 100;
        Assert.InRange(Math.Abs(combined - student.WeightedScore!.Value), 0m, 0.02m);
    }

    [Fact]
    public async Task IP8_MakeUpReplacesOnlyFinalExamAndKeepsFinalGroupProjectScore()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var request = Simple(40, 60, 100, 80);
        request.Components = [new() { Component = ExamType.Project, Group = AssessmentGroup.Final, Weight = 20 }];
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(request, PlanMakeUpRule.ReplacesFinal), default);
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 50));
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 1, new Entry(One, 70));
        var before = await StudentAsync(setup, One);
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Completed, 2, new Entry(One, 90));

        var after = await StudentAsync(setup, One);

        Assert.Equal(70m, after.ProjectScore);
        Assert.Equal(before.ProjectScore, after.ProjectScore);
        Assert.Equal(50m, after.FinalScore);
        Assert.Equal(90m, after.EffectiveExamScore);
        Assert.Equal(86m, after.FinalGroupScore);
        Assert.Equal(75.6m, after.WeightedScore);
        Assert.Equal(54m, before.FinalGroupScore);
    }

    [Fact]
    public async Task IP8_SingleFinalCourseDoesNotWaitForMidterm()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(Simple(0, 100, 100, 100)), default);
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 80));

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);

        Assert.Equal(80m, report!.Students.Single().WeightedScore);
        Assert.Null(report.Students.Single().MidtermGroupScore);
        Assert.Equal(80m, report.Students.Single().FinalGroupScore);
    }

    [Fact]
    public async Task IP8_FrozenTermIsUnchangedAndHasNoGroupColumns()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(Simple(40, 60, 100, 100)), default);
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 80));
        var live = await setup.TermReport.GetAsync(setup.CourseId, default);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);

        var frozen = await setup.TermReport.GetAsync(setup.CourseId, default);

        Assert.True(frozen!.IsFrozen);
        Assert.Null(frozen.Groups);
        Assert.Equal(live!.Students.Single().WeightedScore, frozen.Students.Single().WeightedScore);
        Assert.Equal(72m, frozen.Students.Single().WeightedScore);
        var row = await setup.Context.TermResults.AsNoTracking().SingleAsync();
        Assert.Equal(72m, row.WeightedScore);
        Assert.Equal(40m, row.MidtermWeight);
    }

    [Fact]
    public async Task IP8_ExportsContainGroupColumnsOnlyForGroupedPlans()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, Grouped(Simple(40, 60, 100, 100)), default);
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 80));
        await using var legacy = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(legacy, Plan(midterm: 40, final: 60));
        await AddExamAsync(legacy, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(legacy, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 80));

        foreach (var format in new[] { ReportFormat.Xlsx, ReportFormat.Docx, ReportFormat.Pdf })
        {
            Assert.NotEmpty((await setup.TermReport.ExportAsync(setup.CourseId, format, default))!.Content);
        }
        var workbook = new XLWorkbook(new MemoryStream((await setup.TermReport.ExportAsync(setup.CourseId, ReportFormat.Xlsx, default))!.Content));
        var legacyBook = new XLWorkbook(new MemoryStream((await legacy.TermReport.ExportAsync(legacy.CourseId, ReportFormat.Xlsx, default))!.Content));

        Assert.Contains("Vize Grubu (%40)", Cells(workbook));
        Assert.Contains("Final Grubu (%60)", Cells(workbook));
        Assert.DoesNotContain("Vize Grubu (%40)", Cells(legacyBook));
    }

    private static List<string> Cells(XLWorkbook workbook)
    {
        return workbook.Worksheets.SelectMany(sheet => sheet.CellsUsed()).Select(cell => cell.GetString()).ToList();
    }
}
