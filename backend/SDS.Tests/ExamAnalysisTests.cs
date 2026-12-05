// Sınav analizinin sınıf, madde, çeldirici, açık uçlu ve öğrenme çıktısı ölçülerini doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Analysis;
using SDS.Application.LearningOutcomes;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class ExamAnalysisTests
{
    [Fact]
    public async Task Y5_4_PassRateExcludesAbsent()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync("001", "A", "AAAA");
        await fixture.AddStudentAsync("002", "A", "AABB");
        await fixture.AddStudentAsync("003", "A", "ABBB");
        var absent = await fixture.AddStudentAsync("004", "A", "AAAA");
        await MarkAbsentAsync(fixture, absent);
        await fixture.CalculateAsync();

        var analysis = await CompleteAsync(fixture, [1, 2, 3, 4], absent);

        Assert.Equal(4, analysis.Summary.TotalStudents);
        Assert.Equal(3, analysis.Summary.ParticipatingStudents);
        Assert.Equal(50m, analysis.Summary.SuccessThreshold);
        Assert.Equal(2, analysis.Summary.PassedCount);
        Assert.Equal(66.67m, analysis.Summary.SuccessRate);
        Assert.Null(analysis.Summary.SuccessMessage);
        Assert.Equal(58.33m, analysis.Summary.AverageExcludingLowScores);
        Assert.Empty(analysis.SelectedStudent!.LearningOutcomes!);
    }

    [Fact]
    public void Y5_4_ScoreRangesFollowFormBoundaries()
    {
        var ranges = ClassStatisticsCalculator.ScoreRanges([0m, 15m, 15.5m, 16m, 49.99m, 50m, 88m, 100m]);

        Assert.Equal(["0–15", "16–49", "50–54", "55–59", "60–65", "66–72", "73–79", "80–87", "88–100"], ranges.Select(item => item.Label));
        Assert.Equal([3, 2, 1, 0, 0, 0, 0, 0, 2], ranges.Select(item => item.Count));
        Assert.Equal(37.5m, ranges[0].Percentage);
        Assert.Equal(75m, ClassStatisticsCalculator.AverageExcludingLowScores([10m, 15.99m, 50m, 100m]));
        Assert.Equal(3.13m, AnalysisRounding.Percentage(1, 32));
    }

    [Fact]
    public async Task Y5_5_LetterDistributionUsesFrozenThresholds()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, dc: 55, outcomeThreshold: 80), default);
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Çıktı" }, default);
        await fixture.CompleteExamWithOutcomeAsync(fixture.CourseId, ExamType.Midterm, outcome!.Id, ("111111111", 92m));
        var examId = await fixture.Context.Exams.Select(item => item.Id).SingleAsync();
        var before = await fixture.Analysis.GetAsync(examId, null, default);

        await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, dc: 40, outcomeThreshold: 20), default);
        var after = await fixture.Analysis.GetAsync(examId, null, default);

        foreach (var analysis in new[] { before!, after! })
        {
            Assert.Equal(55m, analysis.Summary.SuccessThreshold);
            Assert.Equal(80m, analysis.Summary.OutcomeSuccessThreshold);
            Assert.Equal(["AA", "BA", "BB", "CB", "CC", "DC", "FF"], analysis.LetterDistribution!.Select(item => item.Letter));
            Assert.Equal(1, analysis.LetterDistribution!.Single(item => item.Letter == "BA").Count);
            Assert.Equal(analysis.Summary.ParticipatingStudents, analysis.LetterDistribution!.Sum(item => item.Count));
        }
    }

    [Fact]
    public async Task Y5_9_DifficultyAndDiscrimination()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await AddTwentyAsync(fixture);

        var analysis = await CompleteAsync(fixture, [1, 2, 3, 4]);

        var first = analysis.Questions.Single(item => item.QuestionNumber == 1);
        Assert.Equal(0.65m, first.Difficulty);
        Assert.Equal(2, first.DifficultyLevel);
        Assert.Equal(0.8m, first.Discrimination);
        Assert.Null(first.DiscriminationNote);
        Assert.Equal((13, 6, 1), (first.CorrectCount, first.WrongCount!.Value, first.BlankCount!.Value));
        Assert.Equal((65m, 30m, 5m), (first.CorrectRate!.Value, first.WrongRate!.Value, first.BlankRate!.Value));
        Assert.All(analysis.Questions, item => Assert.Equal(item.ParticipatingCount, item.CorrectCount + item.WrongCount + item.BlankCount));
    }

    [Theory]
    [InlineData("0.80", 1)]
    [InlineData("0.79", 2)]
    [InlineData("0.60", 2)]
    [InlineData("0.40", 3)]
    [InlineData("0.20", 4)]
    [InlineData("0.19", 5)]
    public void Y5_9_DifficultyLevelBoundaries(string difficulty, int level)
    {
        Assert.Equal(level, ItemAnalysisCalculator.DifficultyLevel(decimal.Parse(difficulty, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Y5_9_FewStudentsReportInsufficientData()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        for (var number = 1; number <= 19; number++) await fixture.AddStudentAsync($"{number:000}", "A", "AAAB");
        await fixture.CalculateAsync();

        var analysis = await CompleteAsync(fixture, [1]);

        Assert.All(analysis.Questions, item => Assert.Null(item.Discrimination));
        Assert.All(analysis.Questions, item => Assert.Equal("Yetersiz veri", item.DiscriminationNote));
        Assert.All(analysis.Choices, item => Assert.Equal("Yetersiz veri", item.GroupNote));
        Assert.All(analysis.Choices.SelectMany(item => item.Choices), item =>
        {
            Assert.Null(item.UpperGroupCount);
            Assert.Null(item.LowerGroupCount);
            Assert.False(item.NeedsReview);
        });
    }

    [Fact]
    public async Task Y5_7_DistractorFlags()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await AddTwentyAsync(fixture);

        var analysis = await CompleteAsync(fixture, [1, 2, 3, 4]);

        var row = analysis.Choices.Single(item => item.QuestionNumber == 2);
        Assert.Equal(5, row.GroupSize);
        var correct = row.Choices.Single(item => item.Option == "A");
        var misleading = row.Choices.Single(item => item.Option == "C");
        var unused = row.Choices.Single(item => item.Option == "E");
        Assert.False(correct.IsNonFunctional);
        Assert.False(correct.NeedsReview);
        Assert.Equal((2, 0), (misleading.UpperGroupCount!.Value, misleading.LowerGroupCount!.Value));
        Assert.True(misleading.NeedsReview);
        Assert.False(misleading.IsNonFunctional);
        Assert.True(unused.IsNonFunctional);
        Assert.False(unused.NeedsReview);
    }

    [Fact]
    public async Task K42_AbsentExcludedFromItemAnalysis()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AA")));
        await fixture.AddStudentAsync("001", "A", "AA");
        var absent = await fixture.AddStudentAsync("002", "A", "BB");
        await MarkAbsentAsync(fixture, absent);
        await fixture.CalculateAsync();

        var analysis = await CompleteAsync(fixture, [1, 2]);

        Assert.All(analysis.Questions, item => Assert.Equal((1, 1, 0, 0), (item.ParticipatingCount, item.CorrectCount, item.WrongCount!.Value, item.BlankCount!.Value)));
        Assert.All(analysis.Questions, item => Assert.Equal(1m, item.Difficulty));
        Assert.All(analysis.Choices, item => Assert.Equal(1, item.ParticipatingCount));
        Assert.Equal(1, analysis.LetterDistribution!.Sum(item => item.Count));
        Assert.Equal(1, analysis.ScoreRanges!.Sum(item => item.Count));
        Assert.Equal(1, Assert.Single(analysis.LearningOutcomes).StudentCount);
    }

    [Fact]
    public void Y5_8_OpenEndedBandBoundaries()
    {
        var bands = ItemAnalysisCalculator.OpenEndedBands([0m, 5m, 10m, 20m, 39m, 40m], 40);

        Assert.Equal(["0", "%1–25", "%26–50", "%51–75", "%76–99", "Tam"], bands.Select(item => item.Label));
        Assert.Equal([1, 2, 1, 0, 1, 1], bands.Select(item => item.Count));
    }

    [Fact]
    public async Task Y5_14_OutcomeContributionsSumToRate()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 3, ("A", "AAA")));
        await fixture.AddStudentAsync("001", "A", "AAB");
        await fixture.AddStudentAsync("002", "A", "ABB");
        await fixture.AddStudentAsync("003", "A", "BBA");
        await fixture.CalculateAsync();

        var analysis = await CompleteAsync(fixture, [1, 2, 3]);

        var outcome = Assert.Single(analysis.LearningOutcomes);
        Assert.Equal(3, outcome.MeasuringQuestionCount);
        Assert.Equal(3, outcome.StudentCount);
        Assert.Equal(44.44m, outcome.RoundedSuccessRate);
        Assert.Equal(outcome.RoundedSuccessRate, outcome.Contributions!.Sum(item => item.Contribution));
        Assert.Equal([66.67m, 33.33m, 33.33m], outcome.Contributions!.Select(item => item.SuccessRate!.Value));
        Assert.All(outcome.Contributions!, item => Assert.Equal(100m, item.SharePercent));
        Assert.Equal("Düşük", outcome.Status);
    }

    [Fact]
    public void Y5_14_RoundedContributionsHaveNoRemainder()
    {
        var measures = Enumerable.Range(1, 3).Select(number => new OutcomeQuestionMeasure(number, 10, 100, false, 50m)).ToList();

        var breakdown = OutcomeBreakdownCalculator.Calculate(measures);

        Assert.Equal(50m, breakdown.RoundedSuccessRate);
        Assert.Equal(50m, breakdown.Contributions.Sum(item => item.Contribution));
    }

    [Fact]
    public async Task Y5_16_UnmeasuredOutcomeIsListed()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var key = ScoringFixture.KeyRequest(100, 2, ("A", "AA"));
        key.Booklets[0].Questions[1].Status = ExamQuestionStatus.Cancelled;
        await fixture.SaveKeyAsync(key);
        await fixture.AddStudentAsync("001", "A", "AA");
        await fixture.CalculateAsync();
        var measured = await CreateOutcomeAsync(fixture, "Birinci");
        var cancelled = await CreateOutcomeAsync(fixture, "İkinci");
        var unmeasured = await CreateOutcomeAsync(fixture, "Üçüncü");
        var current = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.ToDictionary(item => item.Description, item => item.Id);

        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, Complete((current[measured], [1]), (current[cancelled], [2])), default);
        var analysis = (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;

        var rows = analysis.LearningOutcomes.ToDictionary(item => item.Description);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Başarılı", rows[measured].Status);
        Assert.Equal("Yetersiz veri", rows[cancelled].Status);
        Assert.Equal(0, rows[cancelled].MeasuringQuestionCount);
        Assert.Equal("Ölçülmedi", rows[unmeasured].Status);
        Assert.Null(rows[unmeasured].SuccessRate);
        Assert.Empty(rows[unmeasured].QuestionNumbers);
    }

    [Fact]
    public async Task Y5_18_StudentOutcomeSuccessUsesShares()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AA")));
        var student = await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("002", "A", "AA");
        await fixture.CalculateAsync();
        var first = await CreateOutcomeAsync(fixture, "Birinci");
        var second = await CreateOutcomeAsync(fixture, "İkinci");
        var current = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.ToDictionary(item => item.Description, item => item.Id);
        var request = Complete((current[first], [1, 2]), (current[second], [1]));
        request.LearningOutcomeMappings.Mappings[0].Shares = [new QuestionShareInput { QuestionNumber = 1, SharePercent = 50 }];
        request.LearningOutcomeMappings.Mappings[1].Shares = [new QuestionShareInput { QuestionNumber = 1, SharePercent = 50 }];

        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);
        var analysis = (await fixture.Analysis.GetAsync(fixture.ExamId, student, default))!;

        var rows = analysis.SelectedStudent!.LearningOutcomes!.ToDictionary(item => item.Description);
        Assert.Equal(33.33m, rows[first].SuccessRate);
        Assert.Equal("Düşük", rows[first].Status);
        Assert.Equal(rows[first].SuccessRate, rows[first].Contributions.Sum(item => item.Contribution));
        Assert.Equal(100m, rows[second].SuccessRate);
        Assert.Equal("Başarılı", rows[second].Status);
    }

    [Fact]
    public async Task KK6_Y8_6_SharedQuestionNotDoubleCounted()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AA")));
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.CalculateAsync();
        var first = await CreateOutcomeAsync(fixture, "Birinci");
        var second = await CreateOutcomeAsync(fixture, "İkinci");
        var current = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.ToDictionary(item => item.Description, item => item.Id);
        var request = Complete((current[first], [1, 2]), (current[second], [1]));
        request.LearningOutcomeMappings.Mappings[0].Shares = [new QuestionShareInput { QuestionNumber = 1, SharePercent = 60 }];
        request.LearningOutcomeMappings.Mappings[1].Shares = [new QuestionShareInput { QuestionNumber = 1, SharePercent = 40 }];

        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);
        var analysis = (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;

        Assert.Equal(100m, analysis.LearningOutcomes.Sum(item => item.DistributedPoints));
        Assert.Equal(50m, analysis.Summary.Average);
    }

    private static async Task<string> CreateOutcomeAsync(ScoringFixture fixture, string description)
    {
        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = description }, default);
        return description;
    }

    private static CompleteExamRequest Complete(params (Guid Outcome, int[] Numbers)[] mappings)
    {
        return new CompleteExamRequest
        {
            LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest
            {
                Mappings = mappings.Select(item => new LearningOutcomeQuestionMapInput { LearningOutcomeId = item.Outcome, QuestionNumbers = item.Numbers.ToList() }).ToList()
            }
        };
    }

    private static async Task<AnalysisResponse> CompleteAsync(ScoringFixture fixture, int[] numbers, Guid? studentId = null)
    {
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Çıktı" }, default);
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, Complete((outcome!.Id, numbers)), default);
        return (await fixture.Analysis.GetAsync(fixture.ExamId, studentId, default))!;
    }

    private static async Task MarkAbsentAsync(ScoringFixture fixture, Guid studentId)
    {
        var match = await fixture.Context.StudentMatches.SingleAsync(item => item.ImportedStudentId == studentId);
        match.OpticalExamRecordId = null;
        match.OpticalExamRecord = null;
        match.Status = StudentMatchStatus.Absent;
        match.IsAbsent = true;
        await fixture.Context.SaveChangesAsync();
    }

    private static async Task AddTwentyAsync(ScoringFixture fixture)
    {
        var answers = new[]
        {
            "AAAA", "AAAA", "AAAA", "ACAA", "ACAA",
            "AAAB", "AAAB", "AAAB", "AAAB", "AAAB",
            "AABB", "AABB", "BABB", "BABB", "BABB",
            "ABBB", "BBBB", "BBBB", "BBBB", " DBB"
        };
        for (var index = 0; index < answers.Length; index++) await fixture.AddStudentAsync($"{index + 1:000}", "A", answers[index]);
        await fixture.CalculateAsync();
    }

    private static UpdateGradingPolicyRequest Policy(decimal aa, decimal dc, decimal? outcomeThreshold = null)
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = aa,
            BaMinimum = 85,
            BbMinimum = 80,
            CbMinimum = 70,
            CcMinimum = 60,
            DcMinimum = dc,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            OutcomeSuccessThreshold = outcomeThreshold,
            Reason = "Test gerekçesi"
        };
    }
}
