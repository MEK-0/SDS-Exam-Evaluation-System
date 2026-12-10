// T6-05: öğrenci, çıktı ve örnek kâğıt raporlarının ekranla eşitliğini, seçim kuralını, kimlik gizlemeyi ve erişimi doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;
using static SDS.Tests.ArchiveFixture;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class CourseReportServiceTests
{
    private static readonly string[] Answers = ["AAAA", "BBBB", "AABB", "AAAB"];

    [Fact]
    public async Task Y5_25_StudentReport()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture);
        var service = Service(fixture);

        var options = (await service.GetStudentsAsync(offering.CourseId, default))!;
        var report = (await service.GetStudentAsync(offering.CourseId, "200000003", default))!;
        var term = (await new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(offering.CourseId, default))!;

        Assert.Equal(5, options.Count);
        Assert.Equal([ExamType.Midterm, ExamType.Final], report.Exams.Select(item => item.ExamType));
        Assert.All(report.Exams, item => Assert.Equal(50m, item.Score));
        var row = term.Students.Single(item => item.StudentNumber == "200000003");
        Assert.Equal(row, report.Term);
        Assert.Equal([100m, 0m], report.Outcomes.Select(item => item.SuccessRate!.Value));
        Assert.Equal([100m, 100m], report.Outcomes.Select(item => item.DistributedPoints));

        var absent = (await service.GetStudentAsync(offering.CourseId, AbsentNumber, default))!;

        Assert.All(absent.Exams, item => Assert.Null(item.Score));
        Assert.All(absent.Outcomes, item => Assert.Null(item.SuccessRate));
        Assert.Null(await service.GetStudentAsync(offering.CourseId, "111", default));
    }

    [Fact]
    public async Task Y5_26_OutcomeReport()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", Answers, version, ExamType.Midterm, ExamType.Final);
        var unmeasured = new LearningOutcome { Id = Guid.NewGuid(), SetVersionId = version.Id, Code = "D.Ö.Ç.3", Description = "Ölçülmeyen çıktı", DisplayOrder = 3, CreatedAt = DateTime.UtcNow };
        fixture.Context.LearningOutcomes.Add(unmeasured);
        await fixture.Context.SaveChangesAsync();

        var report = (await Service(fixture).GetOutcomesAsync(offering.CourseId, default))!;
        var comparison = (await new TermComparisonService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(await CatalogCourseIdAsync(fixture), default))!;

        var row = comparison.Terms.Single(item => item.CourseId == offering.CourseId);
        Assert.Equal(3, report.Outcomes.Count);
        foreach (var outcome in report.Outcomes.Take(2))
        {
            var expected = row.Outcomes.Single(item => item.OutcomeId == outcome.OutcomeId);
            Assert.Equal(expected.SuccessRate, outcome.SuccessRate);
            Assert.Equal(expected.EarnedPoints, outcome.EarnedPoints);
            Assert.Equal(expected.DistributedPoints, outcome.DistributedPoints);
            Assert.Equal(4, outcome.Questions.Count);
        }
        Assert.Equal(["Başarılı", "Düşük"], report.Outcomes.Take(2).Select(item => item.Status));
        Assert.Equal("Ölçülmedi", report.Outcomes[2].Status);
        Assert.Null(report.Outcomes[2].SuccessRate);
        Assert.Empty(report.Outcomes[2].Questions);
    }

    [Fact]
    public async Task Y5_19_SamplePapersHighMedianLow()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture);

        var samples = (await Service(fixture).GetSamplePapersAsync(offering.ExamIds[0], 1, default))!;

        Assert.Equal(["En yüksek", "Ortanca", "En düşük"], samples.Papers.Select(item => item.Level));
        Assert.Equal(["200000001", "200000003", "200000002"], samples.Papers.Select(item => item.StudentNumber));
        Assert.Equal([100m, 50m, 0m], samples.Papers.Select(item => item.Score));
        var median = samples.Papers[1];
        Assert.Equal(["A", "A", "B", "B"], median.Answers.Select(item => item.StudentAnswer));
        Assert.Equal(["A", "A", "A", "A"], median.Answers.Select(item => item.CorrectAnswer));
        Assert.Equal([25m, 25m, 0m, 0m], median.Answers.Select(item => item.Points!.Value));
        Assert.DoesNotContain(samples.Papers, item => item.StudentNumber == AbsentNumber);
    }

    [Fact]
    public void Y5_19_SamplePapersBreakTiesByNumberAndKeepWhatExists()
    {
        SampleCandidate Candidate(string number, decimal score) => new(Guid.NewGuid(), number, score);

        var tied = SamplePaperSelector.Select([Candidate("3", 50), Candidate("1", 50), Candidate("2", 50)]);
        var two = SamplePaperSelector.Select([Candidate("1", 20), Candidate("2", 80)]);

        Assert.Equal(["1", "2", "3"], tied.Select(item => item.Candidate.StudentNumber));
        Assert.Equal(["En yüksek", "En düşük"], two.Select(item => item.Level));
        Assert.Single(SamplePaperSelector.Select([Candidate("1", 20)]));
        Assert.Empty(SamplePaperSelector.Select([]));
    }

    [Fact]
    public async Task Y5_20_AnonymizedFileContainsNoIdentity()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture);
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == offering.ExamIds[0]);
        exam.EvaluationNote = "GİZLİAD GİZLİSOYAD (200000001) çok başarılı";
        await fixture.Context.SaveChangesAsync();
        var service = Service(fixture);

        foreach (var format in Enum.GetValues<ReportFormat>())
        {
            var student = (await service.ExportStudentAsync(offering.CourseId, "200000001", format, true, default))!;
            var samples = (await service.ExportSamplePapersAsync(offering.ExamIds[0], format, true, SamplePaperSelector.DefaultPerGroup, default))!;

            AssertNoIdentity(student);
            AssertNoIdentity(samples);
            Assert.Contains("Öğrenci 1", Text(student));
            Assert.Contains("Öğrenci 3", Text(samples));
        }

        var identified = (await service.ExportStudentAsync(offering.CourseId, "200000001", ReportFormat.Docx, false, default))!;

        Assert.Contains("200000001", identified.FileName);
        Assert.Contains("Gizliad Gizlisoyad", WordText(identified.Content));
    }

    [Fact]
    public void Y5_20_ScrubberRemovesIdentityFromFreeText()
    {
        var model = new ReportModel(
            new ReportHeader(["BAŞLIK"], []),
            [new ReportSection("S", true, [new ReportTable(null, [new ReportColumn("Metin")], [[ReportCells.Text("IŞIK İNCİ ve inci ışık, no 200000001.")]])])]);

        var scrubbed = ReportAnonymizer.Scrub(model, [new StudentIdentity("200000001", "Işık", "İnci")]);

        var text = scrubbed.Sections[0].Tables[0].Rows[0][0].Text;
        Assert.Equal("[gizlendi] ve [gizlendi], no [gizlendi].", text);
    }

    [Fact]
    public async Task KK9_T6ReportsEqualScreen()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture);
        var service = Service(fixture);
        var screen = (await service.GetOutcomesAsync(offering.CourseId, default))!;
        var student = (await service.GetStudentAsync(offering.CourseId, "200000003", default))!;

        var excel = (await service.ExportOutcomesAsync(offering.CourseId, ReportFormat.Xlsx, default))!;
        var word = (await service.ExportOutcomesAsync(offering.CourseId, ReportFormat.Docx, default))!;
        var pdf = (await service.ExportOutcomesAsync(offering.CourseId, ReportFormat.Pdf, default))!;
        var studentFile = (await service.ExportStudentAsync(offering.CourseId, "200000003", ReportFormat.Xlsx, false, default))!;

        AssertValidWord(word.Content);
        using var workbook = Workbook(excel.Content);
        var cells = RowStartingWith(workbook.Worksheet(1), screen.Outcomes[0].Code);
        Assert.Contains(cells.CellsUsed(), cell => cell.Value.IsNumber && cell.GetValue<decimal>() * 100m == screen.Outcomes[0].SuccessRate!.Value);
        var wordRow = WordRows(word.Content).First(item => item[0] == screen.Outcomes[1].Code);
        Assert.Contains(ReportCells.Percent(screen.Outcomes[1].SuccessRate).Text, wordRow);
        Assert.Contains(ReportCells.Percent(screen.Outcomes[0].SuccessRate).Text, PdfText(pdf.Content));
        Assert.Contains("Öğrenme", PdfText(pdf.Content));
        using var studentWorkbook = Workbook(studentFile.Content);
        Assert.Equal(student.Term!.WeightedScore!.Value, NumberBeside(studentWorkbook.Worksheet(1), "Dönem Notu"));
    }

    [Fact]
    public async Task Y5_25_CourseReportsRequireCourseAccess()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture);
        var outsider = new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider));

        Assert.Null(await outsider.GetStudentsAsync(offering.CourseId, default));
        Assert.Null(await outsider.GetStudentAsync(offering.CourseId, "200000001", default));
        Assert.Null(await outsider.ExportStudentAsync(offering.CourseId, "200000001", ReportFormat.Pdf, false, default));
        Assert.Null(await outsider.GetOutcomesAsync(offering.CourseId, default));
        Assert.Null(await outsider.GetSamplePapersAsync(offering.ExamIds[0], SamplePaperSelector.DefaultPerGroup, default));
        Assert.Null(await outsider.ExportSamplePapersAsync(offering.ExamIds[0], ReportFormat.Pdf, true, SamplePaperSelector.DefaultPerGroup, default));
    }

    internal static void AssertNoIdentity(ReportFile file)
    {
        var all = file.FileName + "\n" + Text(file);
        foreach (var identity in new[] { "Gizliad", "Gizlisoyad", "GİZLİ", "200000001", "200000002", "200000003", "200000004", AbsentNumber })
        {
            Assert.DoesNotContain(identity, all, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static string Text(ReportFile file)
    {
        if (file.FileName.EndsWith(".pdf", StringComparison.Ordinal))
        {
            using var document = PdfDocument.Open(file.Content);
            var information = document.Information;
            return string.Join('\n', PdfText(file.Content), information.Title, information.Subject, information.Author, information.Keywords);
        }
        using var archive = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        var parts = new List<string>();
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            parts.Add(entry.FullName);
            parts.Add(reader.ReadToEnd());
        }
        return string.Join('\n', parts);
    }

    private static async Task<Offering> PrepareAsync(ScoringFixture fixture)
    {
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        return await AddOfferingAsync(fixture, "2023-2024", Answers, version, ExamType.Midterm, ExamType.Final);
    }

    private static CourseReportService Service(ScoringFixture fixture)
    {
        return new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
    }
}
