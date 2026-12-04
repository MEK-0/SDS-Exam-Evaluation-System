// T5a-04: bileşen birleştirme, devamsızlık, eksik veri, proje ve bütünleme kurallarını dönem raporu üzerinden doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.LearningOutcomes;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.AssessmentPlanFixture;

namespace SDS.Tests;

public sealed class ComponentScoreTests
{
    private const string One = "111111111";
    private const string Two = "222222222";

    [Fact]
    public async Task Y5_21_WeightedScoreFollowsCoursePlan()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(midterm: 30, final: 50, project: 20));
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 70));
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 2, new Entry(One, 90));

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);

        var student = Assert.Single(report!.Students);
        Assert.Equal(71m, student.WeightedScore);
        Assert.Equal(90m, student.ProjectScore);
        Assert.Equal([ExamType.Midterm, ExamType.Final, ExamType.Project], report.Components!.Select(item => item.Component));
        Assert.Equal([30m, 50m, 20m], report.Components!.Select(item => item.Weight));
        Assert.Equal(30m, report.Summary.MidtermWeight);
        Assert.Equal(50m, report.Summary.FinalWeight);
    }

    [Fact]
    public async Task K41_MultipleExamsOfComponentAreAveragedByDefault()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(quiz: 100));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, new Entry(One, 80));

        var student = await StudentAsync(setup, One);

        Assert.Equal(70m, student.QuizScore);
        Assert.Equal(70m, student.WeightedScore);
    }

    [Fact]
    public async Task K41_LatestExamOptionUsesOnlyLatest()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(midterm: 50, quiz: 50, combine: ComponentCombineRule.Latest));
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 10));
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 3, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 2, new Entry(One, 80));

        var student = await StudentAsync(setup, One);

        Assert.Equal(60m, student.MidtermScore);
        Assert.Equal(80m, student.QuizScore);
        Assert.Equal(70m, student.WeightedScore);
    }

    [Fact]
    public async Task K41_AbsentExamCountsAsZeroInAverage()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(quiz: 100));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 0, new Entry(One, 80), Entry.Absent(Two));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, Entry.Absent(One), Entry.Absent(Two));

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);

        var attended = report!.Students.Single(item => item.StudentNumber == One);
        var never = report.Students.Single(item => item.StudentNumber == Two);
        Assert.Equal(40m, attended.WeightedScore);
        Assert.False(attended.NeverAttended);
        Assert.Equal(0m, never.WeightedScore);
        Assert.Equal("FF", never.LetterGrade);
        Assert.True(never.NeverAttended);
        Assert.Equal(2, report.Summary.ParticipatingStudents);
        Assert.Equal(1, report.Summary.NeverAttendedStudents);
    }

    [Fact]
    public async Task K41_AbsentSingleExamComponentCountsAsZero()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, Entry.Absent(One));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 50));

        var student = await StudentAsync(setup, One);

        Assert.Equal(0m, student.MidtermScore);
        Assert.Equal(30m, student.WeightedScore);
        Assert.False(student.NeverAttended);
    }

    [Theory]
    [InlineData("draftWithStudents")]
    [InlineData("notEntered")]
    [InlineData("notListed")]
    public async Task K41_UncompletedOrUngradedExamMeansMissingData(string scenario)
    {
        foreach (var rule in new[] { ComponentCombineRule.Average, ComponentCombineRule.Latest })
        {
            await using var setup = await TermPolicyFixture.CreateAsync();
            await SavePlanAsync(setup, Plan(quiz: 100, combine: rule));
            await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 0, new Entry(One, 80));
            if (scenario == "draftWithStudents") await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Draft, 1, new Entry(Two, 100));
            if (scenario == "notEntered") await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, Entry.NotEntered(One));
            if (scenario == "notListed") await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, new Entry(Two, 100));

            var student = await StudentAsync(setup, One);

            Assert.Null(student.QuizScore);
            Assert.Null(student.WeightedScore);
            Assert.Null(student.LetterGrade);
            Assert.Equal("Eksik veri", student.Status);
        }
    }

    [Fact]
    public async Task K41_EmptyDraftIsIgnored()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(quiz: 100, combine: ComponentCombineRule.Latest));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 0, new Entry(One, 80));
        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Draft, 1);

        Assert.Equal(80m, (await StudentAsync(setup, One)).WeightedScore);
    }

    [Fact]
    public async Task K41_ExamAnalysisExcludesAbsentStudents()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync("100000001", "A", "AAAA");
        await fixture.AddStudentAsync("100000002", "A", "AABB");
        var absentId = await fixture.AddStudentAsync("100000003", "A", "    ");
        var match = fixture.Context.StudentMatches.Single(item => item.ImportedStudentId == absentId);
        match.OpticalExamRecordId = null;
        match.Status = StudentMatchStatus.Absent;
        match.IsAbsent = true;
        await fixture.Context.SaveChangesAsync();
        await fixture.CalculateAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
        var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [3, 4] }] } };
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);

        var summary = await fixture.Grades.GetSummaryAsync(fixture.ExamId, default);
        var analysis = await fixture.Analysis.GetAsync(fixture.ExamId, null, default);

        Assert.Equal(2, summary!.GradedStudentCount);
        Assert.Equal(1, summary.AbsentStudentCount);
        Assert.Equal(75m, summary.AverageScore);
        Assert.Equal(50m, summary.LowestScore);
        Assert.Equal(2, analysis!.Summary.ParticipatingStudents);
        Assert.Equal(75m, analysis.Summary.Average);
        Assert.Equal([100m, 100m, 50m, 50m], analysis.Questions.Select(item => item.SuccessRate));
        Assert.All(analysis.Questions, item => Assert.Equal(2, item.ParticipatingCount));
        Assert.Equal(50m, Assert.Single(analysis.LearningOutcomes).SuccessRate);
    }

    [Fact]
    public async Task K5_ProjectDefaultsToZero()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 70));
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 2, new Entry(One, 100));

        var plan = await Courses(setup).GetAssessmentPlanAsync(setup.CourseId, default);
        var student = await StudentAsync(setup, One);

        Assert.True(plan!.IsDefault);
        Assert.Equal(40m, plan.MidtermWeight);
        Assert.Equal(60m, plan.FinalWeight);
        Assert.Equal(0m, plan.ProjectWeight);
        Assert.Equal(ComponentCombineRule.Average, plan.CombineRule);
        Assert.Equal(66m, student.WeightedScore);
    }

    [Fact]
    public async Task K42_ProjectUsesLatestExcelGradeUntilProjectExamExists()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 50, project: 50));
        var midterm = await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry(One, 10));
        var final = await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 1, new Entry(One, 60));
        await AddProjectGradeAsync(setup, final, One, 70, 0);
        await AddProjectGradeAsync(setup, midterm, One, 90, 5);

        Assert.Equal(90m, (await StudentAsync(setup, One)).ProjectScore);

        await AddExamAsync(setup, ExamType.Project, ExamStatus.Draft, 2, new Entry(One, 100));
        var pending = await StudentAsync(setup, One);
        Assert.Null(pending.ProjectScore);
        Assert.Equal("Eksik veri", pending.Status);
    }

    [Fact]
    public async Task K42_CompletedProjectExamOverridesExcelGrade()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 50, project: 50));
        var final = await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 60));
        await AddProjectGradeAsync(setup, final, One, 90, 0);
        await AddExamAsync(setup, ExamType.Project, ExamStatus.Completed, 1, new Entry(One, 40));

        var student = await StudentAsync(setup, One);

        Assert.Equal(40m, student.ProjectScore);
        Assert.Equal(50m, student.WeightedScore);
    }

    [Theory]
    [InlineData(MakeUpPolicy.ReplacesFinal, PlanMakeUpRule.FacultyRule, 50)]
    [InlineData(MakeUpPolicy.ReplacesFinal, PlanMakeUpRule.OnlyIfHigher, 80)]
    [InlineData(MakeUpPolicy.OnlyIfHigher, PlanMakeUpRule.FacultyRule, 80)]
    [InlineData(MakeUpPolicy.OnlyIfHigher, PlanMakeUpRule.ReplacesFinal, 50)]
    public async Task K6_CourseOverridesMakeUpPolicy(MakeUpPolicy faculty, PlanMakeUpRule rule, int expected)
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        TestInstitution.AddPolicyForFirstTerm(setup.Context, 88, 80, 73, 66, 60, 50, makeUpPolicy: faculty);
        await setup.Context.SaveChangesAsync();
        await SavePlanAsync(setup, Plan(final: 100, makeUp: rule));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 80));
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Completed, 1, new Entry(One, 50));

        var student = await StudentAsync(setup, One);

        Assert.Equal((decimal)expected, student.EffectiveExamScore);
        Assert.Equal((decimal)expected, student.WeightedScore);
    }

    [Fact]
    public async Task K6_AbsentOrUnlistedMakeUpKeepsFinal()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 100));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 70), new Entry(Two, 80));
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Completed, 1, Entry.Absent(One));

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);

        Assert.Equal([70m, 80m], report!.Students.Select(item => item.WeightedScore!.Value));
        Assert.All(report.Students, item => Assert.Null(item.MakeUpScore));
    }

    [Fact]
    public async Task K41_DraftMakeUpAffectsOnlyListedStudents()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 100));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 30), new Entry(Two, 80));
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Draft, 1, new Entry(One, 90));

        Assert.Null((await StudentAsync(setup, One)).WeightedScore);
        Assert.Equal(80m, (await StudentAsync(setup, Two)).WeightedScore);
    }

    [Fact]
    public async Task K6_OnlyIfHigherWithMissingFinalMeansMissingData()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 100, makeUp: PlanMakeUpRule.OnlyIfHigher));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, Entry.NotEntered(One));
        await AddExamAsync(setup, ExamType.MakeUp, ExamStatus.Completed, 1, new Entry(One, 90));

        var student = await StudentAsync(setup, One);

        Assert.Null(student.EffectiveExamScore);
        Assert.Equal("Eksik veri", student.Status);
    }

    [Fact]
    public async Task Y3_25_EvaluationOpensWhenPlannedComponentsComplete()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 90, quiz: 10));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 70));

        Assert.False((await Courses(setup).GetCourseAsync(setup.CourseId, default))!.TermEvaluationAvailable);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.TermReport.GetAsync(setup.CourseId, default));
        Assert.Contains("Kısa Sınav", error.Message);

        await AddExamAsync(setup, ExamType.Quiz, ExamStatus.Completed, 1, new Entry(One, 100));

        Assert.True((await Courses(setup).GetCourseAsync(setup.CourseId, default))!.TermEvaluationAvailable);
        Assert.True((await Courses(setup).GetCoursesAsync(default)).Single(item => item.Id == setup.CourseId).TermEvaluationAvailable);
        Assert.Equal(73m, (await StudentAsync(setup, One)).WeightedScore);
    }

    [Fact]
    public async Task Y3_25_SingleFinalPlanWorksAndZeroWeightMissingIsIgnored()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await SavePlanAsync(setup, Plan(final: 100));
        await AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 0, new Entry(One, 70));
        await AddExamAsync(setup, ExamType.Midterm, ExamStatus.Draft, 1, new Entry(One, 10));

        Assert.True((await Courses(setup).GetCourseAsync(setup.CourseId, default))!.TermEvaluationAvailable);
        Assert.Equal(70m, (await StudentAsync(setup, One)).WeightedScore);
    }

    [Fact]
    public void Y5_21_WeightedScoreIsCappedAtHundred()
    {
        var weights = new AssessmentWeights(40, 60);

        Assert.Equal(100m, weights.WeightedScore(_ => 120m));
    }
}
