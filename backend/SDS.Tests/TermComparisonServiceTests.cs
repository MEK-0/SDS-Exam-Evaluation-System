// T6-03: katalog dersinin dönem karşılaştırmasının dönem raporuyla eşitliğini, çıktı sürümlerini, erişimi ve dosya çıktısını doğrular.
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.ArchiveFixture;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class TermComparisonServiceTests
{
    [Fact]
    public async Task Y5_22_ComparisonMatchesTermReports()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var newer = await AddOfferingAsync(fixture, "2025-2026", ["AAAA", "BBBB", "AABB", "BBBB"], version, ExamType.Midterm, ExamType.Final);
        var older = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "AAAA"], version, ExamType.Midterm, ExamType.Final);
        await new TermResultFreezer(fixture.Context).FreezeAsync(older.TermId, default);
        var term = await fixture.Context.Terms.SingleAsync(item => item.Id == older.TermId);
        term.Status = TermStatus.Closed;
        await fixture.Context.SaveChangesAsync();
        await AddExamAsync(fixture, newer.CourseId, ExamType.Quiz, ["BBBB", "BBBB", "BBBB"], version);

        var response = (await Comparison(fixture).GetAsync(await CatalogCourseIdAsync(fixture), default))!;

        var rows = response.Terms.Where(item => item.CourseId != fixture.CourseId).ToList();
        Assert.Equal([older.CourseId, newer.CourseId], rows.Select(item => item.CourseId));
        foreach (var row in rows)
        {
            var report = (await new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(row.CourseId, default))!;
            Assert.Equal(report.Summary.ParticipatingStudents, row.ParticipatingStudents);
            Assert.Equal(report.Summary.WeightedAverage, row.Average);
            Assert.Equal(report.Summary.SuccessRate, row.PassRate);
            Assert.Equal(report.IsFrozen, row.IsFrozen);
            Assert.Equal(report.MethodVersion, row.MethodVersion);
        }

        Assert.True(rows[0].IsFrozen);
        Assert.False(rows[1].IsFrozen);
        var first = response.Outcomes.Single(item => item.Description == "Birinci çıktı");
        var value = rows[1].Outcomes.Single(item => item.OutcomeId == first.OutcomeId);
        Assert.Equal(150m, value.DistributedPoints);
        Assert.Equal(50m, value.EarnedPoints);
        Assert.Equal(33.33m, value.SuccessRate);
        Assert.True(response.CanCompare);
        Assert.False(response.HasMultipleOutcomeVersions);
    }

    [Fact]
    public async Task Y5_22_ComparisonShowsNoDataAndSingleTermState()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var catalogCourseId = await CatalogCourseIdAsync(fixture);

        var single = (await Comparison(fixture).GetAsync(catalogCourseId, default))!;

        Assert.False(single.CanCompare);
        Assert.NotNull(single.Message);
        var row = Assert.Single(single.Terms);
        Assert.False(row.HasData);
        Assert.Null(row.ParticipatingStudents);
        Assert.Null(row.Average);
        Assert.Null(row.PassRate);
        Assert.Contains("Vize", row.Note);

        var file = (await Comparison(fixture).ExportAsync(catalogCourseId, ReportFormat.Docx, default))!;

        Assert.Contains("Veri yok", WordText(file.Content));
    }

    [Fact]
    public async Task Y5_23_ChangedOutcomeVersionIsNotMerged()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var firstVersion = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var secondVersion = await AddVersionAsync(fixture, 2, "Birinci çıktı", "İkinci çıktı yeniden yazıldı");
        var older = await AddOfferingAsync(fixture, "2023-2024", ["AAAA"], firstVersion, ExamType.Midterm);
        var newer = await AddOfferingAsync(fixture, "2024-2025", ["AABB"], secondVersion, ExamType.Midterm);

        var response = (await Comparison(fixture).GetAsync(await CatalogCourseIdAsync(fixture), default))!;

        Assert.True(response.HasMultipleOutcomeVersions);
        Assert.Equal(4, response.Outcomes.Count);
        Assert.Equal([1, 1, 2, 2], response.Outcomes.Select(item => item.VersionNo));
        var oldRow = response.Terms.Single(item => item.CourseId == older.CourseId);
        var newRow = response.Terms.Single(item => item.CourseId == newer.CourseId);
        Assert.False(oldRow.OutcomeVersionChanged);
        Assert.True(newRow.OutcomeVersionChanged);
        Assert.Empty(oldRow.Outcomes.Select(item => item.OutcomeId).Intersect(newRow.Outcomes.Select(item => item.OutcomeId)));
        var change = Assert.Single(response.DefinitionChanges);
        Assert.Equal("D.Ö.Ç.2", change.Code);
        Assert.Equal(["İkinci çıktı", "İkinci çıktı yeniden yazıldı"], change.Versions.Select(item => item.Description));
    }

    [Fact]
    public async Task Y5_22_ComparisonRequiresAccess()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA"], version, ExamType.Midterm);
        var catalogCourseId = await CatalogCourseIdAsync(fixture);
        var outsider = new TermComparisonService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider));

        Assert.Null(await outsider.GetAsync(catalogCourseId, default));
        Assert.Null(await outsider.ExportAsync(catalogCourseId, ReportFormat.Xlsx, default));

        fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = offering.CourseId, UserId = fixture.OutsiderId, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        var response = await outsider.GetAsync(catalogCourseId, default);

        Assert.Equal(2, response!.Terms.Count);
        var json = JsonSerializer.Serialize(response);
        Assert.DoesNotContain("Gizliad", json);
        Assert.DoesNotContain("200000001", json);
        Assert.DoesNotContain(AbsentNumber, json);
    }

    [Fact]
    public async Task K38_ComparisonRejectsUnknownMethodVersion()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        await AddOfferingAsync(fixture, "2023-2024", ["AAAA"], version, ExamType.Midterm);
        foreach (var result in fixture.Context.ExamResults) result.MethodVersion = 99;
        await fixture.Context.SaveChangesAsync();
        var catalogCourseId = await CatalogCourseIdAsync(fixture);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Comparison(fixture).GetAsync(catalogCourseId, default));
    }

    [Fact]
    public async Task KK9_ComparisonExportEqualsScreen()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "BBBB", "AABB"], version, ExamType.Midterm, ExamType.Final);
        await AddOfferingAsync(fixture, "2024-2025", ["AAAB", "AAAA"], version, ExamType.Midterm, ExamType.Final);
        var catalogCourseId = await CatalogCourseIdAsync(fixture);
        var service = Comparison(fixture);
        var screen = (await service.GetAsync(catalogCourseId, default))!;

        var excel = (await service.ExportAsync(catalogCourseId, ReportFormat.Xlsx, default))!;
        var word = (await service.ExportAsync(catalogCourseId, ReportFormat.Docx, default))!;
        var pdf = (await service.ExportAsync(catalogCourseId, ReportFormat.Pdf, default))!;

        Assert.EndsWith("donem-karsilastirma.xlsx", excel.FileName);
        AssertValidWord(word.Content);
        using var workbook = Workbook(excel.Content);
        var sheet = workbook.Worksheet(1);
        var wordRows = WordRows(word.Content);
        var pdfText = PdfText(pdf.Content);
        foreach (var row in screen.Terms.Where(item => item.HasData))
        {
            var cells = RowStartingWith(sheet, row.TermName);
            Assert.Equal(row.ParticipatingStudents!.Value, cells.Cell(2).GetValue<int>());
            Assert.Equal(ReportCells.Number(row.Average).Number!.Value, cells.Cell(3).GetValue<decimal>());
            Assert.Equal(ReportCells.Percent(row.PassRate).Number!.Value, cells.Cell(4).GetValue<decimal>() * 100m);
            var wordRow = wordRows.First(item => item[0] == row.TermName);
            Assert.Equal(ReportCells.Number(row.Average).Text, wordRow[2]);
            Assert.Equal(ReportCells.Percent(row.PassRate).Text, wordRow[3]);
            Assert.Contains(ReportCells.Number(row.Average).Text, pdfText);
        }

        var outcomeRows = sheet.RowsUsed().Where(item => item.Cell(1).GetString() == screen.Outcomes[0].Code).ToList();
        var withData = screen.Terms.Select((item, index) => (item, index)).Where(item => item.item.HasData);
        foreach (var (term, index) in withData)
        {
            var expected = term.Outcomes.Single(item => item.OutcomeId == screen.Outcomes[0].OutcomeId).SuccessRate!.Value;
            Assert.Equal(expected, outcomeRows[0].Cell(3 + index).GetValue<decimal>() * 100m);
        }
    }

    private static TermComparisonService Comparison(ScoringFixture fixture)
    {
        return new TermComparisonService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
    }
}
