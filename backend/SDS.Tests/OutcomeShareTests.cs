// Sorunun birden fazla öğrenme çıktısına puan payıyla bağlanmasını, ağırlıklı başarıyı ve sürüm notunu doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AnswerKeys;
using SDS.Application.Analysis;
using SDS.Application.LearningOutcomes;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class OutcomeShareTests
{
    [Fact]
    public async Task Y4_1_SharesMustTotalHundred()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(fixture);

        var invalid = new[]
        {
            Request(Map(first, [1], (1, 60m)), Map(second, [1], (1, 30m))),
            Request(Map(first, [1], (1, 60m)), Map(second, [1], (1, 50m))),
            Request(Map(first, [1]), Map(second, [1])),
            Request(Map(first, [1], (1, 100m)), Map(second, [1], (1, 0m))),
            Request(Map(first, [1], (1, 66.665m)), Map(second, [1], (1, 33.335m))),
            Request(Map(first, [1], (1, 50m))),
            Request(Map(first, [1], (2, 100m)))
        };
        foreach (var request in invalid)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => fixture.Outcomes.SaveOutcomeMappingsAsync(fixture.ExamId, request, default));
            await Assert.ThrowsAsync<ArgumentException>(() => fixture.Outcomes.CompleteExamAsync(fixture.ExamId, new CompleteExamRequest { LearningOutcomeMappings = request }, default));
        }
        Assert.Equal(0, await fixture.Context.QuestionLearningOutcomes.CountAsync());

        var page = await fixture.Outcomes.SaveOutcomeMappingsAsync(fixture.ExamId, Request(Map(first, [1, 2], (1, 60m)), Map(second, [1], (1, 40m))), default);

        var firstShares = page!.QuestionMappings.Single(item => item.LearningOutcomeId == first).Shares;
        Assert.Equal([(1, 60m), (2, 100m)], firstShares.Select(item => (item.QuestionNumber, item.SharePercent)));
        Assert.Equal(40m, Assert.Single(page.QuestionMappings.Single(item => item.LearningOutcomeId == second).Shares).SharePercent);
    }

    [Theory]
    [InlineData(1, "100")]
    [InlineData(2, "50;50")]
    [InlineData(3, "33.34;33.33;33.33")]
    [InlineData(7, "14.32;14.28;14.28;14.28;14.28;14.28;14.28")]
    public void Y4_1_EqualSplitGivesRemainderToFirst(int count, string expected)
    {
        var shares = OutcomeShareRules.SplitEqually(count);

        Assert.Equal(expected.Split(';').Select(item => decimal.Parse(item, System.Globalization.CultureInfo.InvariantCulture)), shares);
        Assert.Equal(100m, shares.Sum());
    }

    [Fact]
    public async Task Y4_1_OutcomeSuccessIsPointWeighted()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(fixture);

        var analysis = await CompleteAsync(fixture, Request(Map(first, [1, 2], (1, 50m)), Map(second, [1], (1, 50m))));

        var firstRow = analysis.LearningOutcomes.Single(item => item.Id == first);
        var secondRow = analysis.LearningOutcomes.Single(item => item.Id == second);
        Assert.Equal(66.67m, decimal.Round(firstRow.SuccessRate!.Value, 2));
        Assert.Equal(100m, secondRow.SuccessRate);
        Assert.Equal(60m, firstRow.DistributedPoints);
        Assert.Equal(40m, secondRow.DistributedPoints);
        Assert.Equal([(1, 50m), (2, 100m)], firstRow.Shares.Select(item => (item.QuestionNumber, item.SharePercent)));
    }

    [Fact]
    public async Task Y4_1_NoDoubleCountingInOverall()
    {
        await using var single = await ScoringFixture.CreateAsync();
        var (singleFirst, _) = await SetUpAsync(single);
        var singleAnalysis = await CompleteAsync(single, Request(Map(singleFirst, [1, 2])));
        await using var shared = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(shared);

        var analysis = await CompleteAsync(shared, Request(Map(first, [1, 2], (1, 33.34m)), Map(second, [1], (1, 66.66m))));

        Assert.Equal(singleAnalysis.Summary, analysis.Summary);
        Assert.Equal(singleAnalysis.Questions, analysis.Questions);
        Assert.Equal(80m, analysis.Summary.Average);
        Assert.Equal(100m, analysis.LearningOutcomes.Sum(item => item.DistributedPoints));
        Assert.Equal(100m, singleAnalysis.LearningOutcomes.Sum(item => item.DistributedPoints));
    }

    [Fact]
    public async Task Y4_1_UnmappedAndCancelledQuestionsStayOutOfOutcomeTotals()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var request = ScoringFixture.KeyRequest(100, 4, ("A", "AAAA"));
        request.Booklets[0].Questions[1].Status = ExamQuestionStatus.Cancelled;
        await fixture.SaveKeyAsync(request);
        await fixture.AddStudentAsync("001", "A", "AAAA");
        await fixture.CalculateAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Çıktı" }, default);

        var analysis = await CompleteAsync(fixture, Request(Map(outcome!.Id, [1, 2])));

        var row = Assert.Single(analysis.LearningOutcomes);
        Assert.Equal(25m, row.DistributedPoints);
        Assert.Equal(100m, row.SuccessRate);
        Assert.Equal([1, 2], row.QuestionNumbers);
    }

    [Fact]
    public async Task Y4_1_EqualPointSingleOutcomeResultMatchesSimpleAverage()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync("001", "A", "AAAB");
        await fixture.AddStudentAsync("002", "A", "ABBB");
        await fixture.AddStudentAsync("003", "A", "ABAB");
        await fixture.CalculateAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Çıktı" }, default);

        var analysis = await CompleteAsync(fixture, Request(Map(outcome!.Id, [1, 2, 3])));

        var simpleAverage = analysis.Questions.Where(item => item.QuestionNumber <= 3).Average(item => item.SuccessRate);
        Assert.Equal(simpleAverage, Assert.Single(analysis.LearningOutcomes).SuccessRate);
    }

    [Fact]
    public async Task Y4_1_SharesSurviveNewOutcomeVersionAndAnswerKeyResave()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(fixture);
        await fixture.Outcomes.SaveOutcomeMappingsAsync(fixture.ExamId, Request(Map(first, [1], (1, 70m)), Map(second, [1], (1, 30m))), default);

        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Üçüncü çıktı" }, default);
        await fixture.SaveKeyAsync(KeyRequest());

        var page = await fixture.Outcomes.GetExamPageAsync(fixture.ExamId, default);
        var shares = page!.QuestionMappings
            .Select(item => (page.Outcomes.Single(outcome => outcome.Id == item.LearningOutcomeId).Description, Assert.Single(item.Shares).SharePercent))
            .OrderBy(item => item.Description, StringComparer.Ordinal)
            .ToList();
        Assert.DoesNotContain(page.QuestionMappings, item => item.LearningOutcomeId == first || item.LearningOutcomeId == second);
        Assert.Equal([("Birinci", 70m), ("İkinci", 30m)], shares.OrderByDescending(item => item.SharePercent));
    }

    [Fact]
    public async Task Y4_1_CompletedExamSharesCannotChange()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(fixture);
        await CompleteAsync(fixture, Request(Map(first, [1], (1, 70m)), Map(second, [1], (1, 30m))));
        var changed = Request(Map(first, [1], (1, 10m)), Map(second, [1], (1, 90m)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Outcomes.SaveOutcomeMappingsAsync(fixture.ExamId, changed, default));
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, new CompleteExamRequest { LearningOutcomeMappings = changed }, default);

        var stored = await fixture.Context.QuestionLearningOutcomes.AsNoTracking().Select(item => item.SharePercent).ToListAsync();
        Assert.Equal([30m, 70m], stored.Order());
    }

    [Fact]
    public async Task Y4_1_ExcelShowsDistributedPointsPerOutcome()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (first, second) = await SetUpAsync(fixture);
        await CompleteAsync(fixture, Request(Map(first, [1, 2], (1, 50m)), Map(second, [1], (1, 50m))));

        var bytes = await fixture.Analysis.ExportAsync(fixture.ExamId, default);

        using var workbook = new XLWorkbook(new MemoryStream(bytes!));
        var sheet = workbook.Worksheet("Öğrenme Çıktıları");
        Assert.Equal("Dağıtılan Puan", sheet.Cell(1, 5).GetString());
        var rows = Enumerable.Range(2, 2).ToDictionary(row => sheet.Cell(row, 2).GetString(), row => (sheet.Cell(row, 3).GetString(), sheet.Cell(row, 5).GetValue<decimal>()));
        Assert.Equal(("S1 (%50), S2", 60m), rows["Birinci"]);
        Assert.Equal(("S1 (%50)", 40m), rows["İkinci"]);
    }

    [Fact]
    public async Task KK3_Y5_23_TermReportFlagsChangedOutcomes()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 80m));
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Final, ("111111111", 70m));

        var report = await fixture.TermReport.GetAsync(fixture.CourseId, default);
        var bytes = await fixture.TermReport.ExportAsync(fixture.CourseId, default);

        Assert.NotNull(report!.OutcomeNotice);
        Assert.StartsWith("Çıktı tanımı değişti", report.OutcomeNotice.Message);
        Assert.Equal([(ExamType.Midterm, 1), (ExamType.Final, 2)], report.OutcomeNotice.Exams.Select(item => (item.ExamType, item.VersionNo)));
        using var workbook = new XLWorkbook(new MemoryStream(bytes!));
        Assert.Contains(workbook.Worksheet(1).CellsUsed(), cell => cell.GetString() == report.OutcomeNotice.Message);

        await fixture.SetTermStatusAsync(fixture.TermId, TermStatus.Closed);
        Assert.NotNull((await fixture.TermReport.GetAsync(fixture.CourseId, default))!.OutcomeNotice);
    }

    [Fact]
    public async Task KK3_Y5_23_TermReportWithSameOutcomeVersionHasNoNotice()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Ortak çıktı" }, default);
        await fixture.CompleteExamWithOutcomeAsync(fixture.CourseId, ExamType.Midterm, outcome!.Id, ("111111111", 80m));
        await fixture.CompleteExamWithOutcomeAsync(fixture.CourseId, ExamType.Final, outcome.Id, ("111111111", 70m));

        var report = await fixture.TermReport.GetAsync(fixture.CourseId, default);

        Assert.Null(report!.OutcomeNotice);
    }

    private static UpdateAnswerKeyRequest KeyRequest()
    {
        var request = ScoringFixture.KeyRequest(100, 2, ("A", "AA"));
        request.DynamicScoring = false;
        request.Questions[0].Points = 80;
        request.Questions[1].Points = 20;
        return request;
    }

    private static async Task<(Guid First, Guid Second)> SetUpAsync(ScoringFixture fixture)
    {
        await fixture.SaveKeyAsync(KeyRequest());
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("002", "A", "AB");
        await fixture.CalculateAsync();
        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Birinci" }, default);
        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "İkinci" }, default);
        var outcomes = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.ToList();
        return (outcomes[0].Id, outcomes[1].Id);
    }

    private static LearningOutcomeQuestionMapInput Map(Guid outcomeId, int[] numbers, params (int Number, decimal Share)[] shares)
    {
        return new LearningOutcomeQuestionMapInput
        {
            LearningOutcomeId = outcomeId,
            QuestionNumbers = numbers.ToList(),
            Shares = shares.Select(item => new QuestionShareInput { QuestionNumber = item.Number, SharePercent = item.Share }).ToList()
        };
    }

    private static SaveLearningOutcomeMappingsRequest Request(params LearningOutcomeQuestionMapInput[] mappings)
    {
        return new SaveLearningOutcomeMappingsRequest { Mappings = mappings.ToList() };
    }

    private static async Task<AnalysisResponse> CompleteAsync(ScoringFixture fixture, SaveLearningOutcomeMappingsRequest mappings)
    {
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, new CompleteExamRequest { LearningOutcomeMappings = mappings }, default);
        return (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;
    }
}
