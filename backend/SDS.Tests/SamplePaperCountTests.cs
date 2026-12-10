// Örnek kâğıt sayısı: her gruptan istenen öğrenci sayısını, grupların çakışmamasını, yetersiz öğrenci uyarısını ve 400 doğrulamalarını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

public sealed class SamplePaperCountTests
{
    private static IReadOnlyList<SampleCandidate> Students(int count, Func<int, decimal>? score = null)
    {
        return Enumerable.Range(1, count)
            .Select(index => new SampleCandidate(Guid.NewGuid(), index.ToString("D3"), score?.Invoke(index) ?? 100 - index))
            .ToList();
    }

    private static string[] Numbers(IReadOnlyList<SampleSelection> selections, string level)
    {
        return selections.Where(item => item.Level == level).Select(item => item.Candidate.StudentNumber).ToArray();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void R6_1_SelectsRequestedCountFromEachGroup(int perGroup)
    {
        var selections = SamplePaperSelector.Select(Students(40), perGroup);

        Assert.Equal(perGroup * 3, selections.Count);
        Assert.Equal(perGroup, selections.Count(item => item.Level == SamplePaperSelector.Highest));
        Assert.Equal(perGroup, selections.Count(item => item.Level == SamplePaperSelector.Median));
        Assert.Equal(perGroup, selections.Count(item => item.Level == SamplePaperSelector.Lowest));
    }

    [Fact]
    public void R6_2_HighestTakesTopLowestTakesBottomMedianSurroundsMedian()
    {
        var selections = SamplePaperSelector.Select(Students(21), 3);

        Assert.Equal(["001", "002", "003"], Numbers(selections, SamplePaperSelector.Highest));
        Assert.Equal(["019", "020", "021"], Numbers(selections, SamplePaperSelector.Lowest));
        Assert.Equal(["010", "011", "012"], Numbers(selections, SamplePaperSelector.Median));
        Assert.Equal(["011"], Numbers(SamplePaperSelector.Select(Students(21), 1), SamplePaperSelector.Median));
    }

    [Theory]
    [InlineData(30, 5)]
    [InlineData(9, 3)]
    [InlineData(7, 3)]
    [InlineData(4, 5)]
    [InlineData(2, 10)]
    public void R6_3_GroupsNeverShareAStudent(int count, int perGroup)
    {
        var selections = SamplePaperSelector.Select(Students(count), perGroup);

        Assert.Equal(selections.Count, selections.Select(item => item.Candidate.StudentId).Distinct().Count());
        Assert.Equal(Math.Min(count, perGroup * 3), selections.Count);
    }

    [Fact]
    public void R6_4_FewStudentsAreSplitWithoutOverlapAndWarningIsReported()
    {
        var seven = SamplePaperSelector.Select(Students(7), 3);
        var two = SamplePaperSelector.Select(Students(2), 1);

        Assert.Equal(["001", "002", "003"], Numbers(seven, SamplePaperSelector.Highest));
        Assert.Equal(["004", "005"], Numbers(seven, SamplePaperSelector.Median).Order());
        Assert.Equal(["006", "007"], Numbers(seven, SamplePaperSelector.Lowest));
        Assert.Equal(["En yüksek", "En düşük"], two.Select(item => item.Level));
        Assert.True(SamplePaperSelector.IsShort(7, 3));
        Assert.False(SamplePaperSelector.IsShort(9, 3));
        Assert.Contains("karşılanamadı", SamplePaperSelector.ShortageMessage(7, 3));
    }

    [Fact]
    public void R6_5_TiesKeepStudentNumberOrderAcrossGroups()
    {
        var tied = Students(6, _ => 50).Reverse().ToList();

        var selections = SamplePaperSelector.Select(tied, 2);

        Assert.Equal(["001", "002"], Numbers(selections, SamplePaperSelector.Highest));
        Assert.Equal(["005", "006"], Numbers(selections, SamplePaperSelector.Lowest));
        Assert.Equal(["003", "004"], Numbers(selections, SamplePaperSelector.Median).Order());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    public void R6_6_SelectorRejectsOutOfRangeCount(int perGroup)
    {
        var error = Assert.Throws<ArgumentException>(() => SamplePaperSelector.Select(Students(5), perGroup));

        Assert.Equal(SamplePaperSelector.InvalidPerGroupMessage, error.Message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("11")]
    [InlineData("abc")]
    [InlineData("2.5")]
    [InlineData("-3")]
    public void R6_6_QueryParsingRejectsInvalidValues(string value)
    {
        Assert.Throws<ArgumentException>(() => SamplePaperSelector.ParsePerGroup(value));
    }

    [Fact]
    public void R6_6_QueryParsingDefaultsToThreeAndAcceptsRange()
    {
        Assert.Equal(3, SamplePaperSelector.ParsePerGroup(null));
        Assert.Equal(1, SamplePaperSelector.ParsePerGroup("1"));
        Assert.Equal(10, SamplePaperSelector.ParsePerGroup("10"));
    }

    [Fact]
    public async Task R6_7_ServiceHonoursCountWarnsWhenShortAndRejectsInvalid()
    {
        await using var fixture = await PrepareAsync();
        var service = Service(fixture);

        var one = (await service.GetSamplePapersAsync(fixture.ExamId, 1, default))!;
        var five = (await service.GetSamplePapersAsync(fixture.ExamId, 5, default))!;

        Assert.Equal(3, one.Papers.Count);
        Assert.Equal(1, one.PerGroup);
        Assert.Null(one.Warning);
        Assert.Equal(3, five.Papers.Count);
        Assert.Equal(5, five.PerGroup);
        Assert.Contains("karşılanamadı", five.Warning);
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetSamplePapersAsync(fixture.ExamId, 0, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ExportSamplePapersAsync(fixture.ExamId, ReportFormat.Pdf, true, 11, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ExportSampleOpticalFormsAsync(fixture.ExamId, true, 0, default));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task R6_8_OpticalPdfHasOnePagePerSelectedStudent(int perGroup)
    {
        await using var fixture = await PrepareAsync();
        var samples = (await Service(fixture).GetSamplePapersAsync(fixture.ExamId, perGroup, default))!;

        var file = (await Service(fixture).ExportSampleOpticalFormsAsync(fixture.ExamId, true, perGroup, default))!;

        using var document = PdfDocument.Open(file.Content);
        Assert.Equal(samples.Papers.Count, document.NumberOfPages);
    }

    [Fact]
    public async Task R6_9_OutsiderGetsNullForEveryCount()
    {
        await using var fixture = await PrepareAsync();
        var outsider = new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider));

        Assert.Null(await outsider.GetSamplePapersAsync(fixture.ExamId, 5, default));
        Assert.Null(await outsider.ExportSamplePapersAsync(fixture.ExamId, ReportFormat.Pdf, true, 5, default));
        Assert.Null(await outsider.ExportSampleOpticalFormsAsync(fixture.ExamId, true, 5, default));
    }

    private static CourseReportService Service(ScoringFixture fixture)
    {
        return new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
    }

    private static async Task<ScoringFixture> PrepareAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync("210000001", "A", "AAAA");
        await fixture.AddStudentAsync("210000002", "A", "AABB");
        await fixture.AddStudentAsync("210000003", "A", "BBBB");
        await fixture.CalculateAsync();
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();
        return fixture;
    }
}
