// T6-06: MÜDEK ders dosyasının bölümlerini, önlemlerin sonraki döneme taşınmasını, dönem kilidini ve erişimi doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.ArchiveFixture;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class CourseFileServiceTests
{
    private static readonly string[] Answers = ["AAAA", "BBBB", "AABB", "AAAB"];

    [Fact]
    public async Task Y5_28_CourseFileContainsAllSections()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture, "2023-2024", Answers);
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == offering.ExamIds[0]);
        exam.EvaluationNote = "Vize soruları dengeliydi";
        exam.ExamDate = new DateOnly(2023, 11, 15);
        await fixture.Context.SaveChangesAsync();
        var service = Service(fixture, fixture.Instructor);
        await service.SaveEvaluationAsync(offering.CourseId, new SaveCourseEvaluationRequest { Evaluation = "Dönem verimli geçti", Measures = "Ek uygulama saati" }, default);
        var analysis = (await new AnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(offering.ExamIds[0], null, default))!;
        var outcomes = (await new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetOutcomesAsync(offering.CourseId, default))!;

        var excel = (await service.ExportAsync(offering.CourseId, ReportFormat.Xlsx, true, default))!;
        var word = (await service.ExportAsync(offering.CourseId, ReportFormat.Docx, true, default))!;
        var pdf = (await service.ExportAsync(offering.CourseId, ReportFormat.Pdf, true, default))!;

        AssertValidWord(word.Content);
        using var workbook = Workbook(excel.Content);
        Assert.Equal(["Ders Bilgileri", "Sınavlar", "Öğrenme Çıktıları", "Örnek Kâğıtlar", "Değerlendirme"], workbook.Worksheets.Select(item => item.Name));
        var examRow = RowStartingWith(workbook.Worksheet("Sınavlar"), "Vize");
        Assert.Equal("15.11.2023", examRow.Cell(2).GetString());
        Assert.Equal(analysis.Summary.ParticipatingStudents, examRow.Cell(3).GetValue<int>());
        Assert.Equal(ReportCells.Number(analysis.Summary.Average).Number!.Value, examRow.Cell(4).GetValue<decimal>());
        Assert.Equal(analysis.Summary.SuccessRate!.Value, examRow.Cell(5).GetValue<decimal>() * 100m);
        var text = WordText(word.Content);
        Assert.Contains("Vize soruları dengeliydi", text);
        Assert.Contains("Vize - Ortanca", text);
        Assert.Contains("Final - En düşük", text);
        Assert.Contains("Dönem verimli geçti", text);
        Assert.Contains("Ek uygulama saati", text);
        var outcomeRow = WordRows(word.Content).First(item => item[0] == outcomes.Outcomes[0].Code && item.Count == 7);
        Assert.Equal(ReportCells.Percent(outcomes.Outcomes[0].SuccessRate).Text, outcomeRow[3]);
        Assert.Contains("MÜDEK", PdfText(pdf.Content));
    }

    [Fact]
    public async Task Y5_20_CourseFileIsAnonymousByChoice()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture, "2023-2024", Answers);
        var service = Service(fixture, fixture.Instructor);
        await service.SaveEvaluationAsync(offering.CourseId, new SaveCourseEvaluationRequest { Evaluation = "Gizliad Gizlisoyad (200000001) derece yaptı" }, default);

        foreach (var format in Enum.GetValues<ReportFormat>())
        {
            var file = (await service.ExportAsync(offering.CourseId, format, true, default))!;

            CourseReportServiceTests.AssertNoIdentity(file);
            Assert.Contains("Öğrenci 1", CourseReportServiceTests.Text(file));
        }

        var identified = (await service.ExportAsync(offering.CourseId, ReportFormat.Docx, false, default))!;

        Assert.Contains("200000001", WordText(identified.Content));
    }

    [Fact]
    public async Task Y5_34_MeasuresCarryToNextTerm()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var older = await AddOfferingAsync(fixture, "2023-2024", ["BBBB", "AABB"], version, ExamType.Midterm, ExamType.Final);
        var newer = await AddOfferingAsync(fixture, "2024-2025", ["AAAA", "AAAB"], version, ExamType.Midterm, ExamType.Final);
        var service = Service(fixture, fixture.Instructor);
        await service.SaveEvaluationAsync(older.CourseId, new SaveCourseEvaluationRequest { Measures = "Haftalık kısa sınav eklenecek" }, default);

        var response = (await service.GetEvaluationAsync(newer.CourseId, default))!;
        var reports = new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
        var before = (await reports.GetOutcomesAsync(older.CourseId, default))!;
        var now = (await reports.GetOutcomesAsync(newer.CourseId, default))!;

        Assert.Null(response.Measures);
        Assert.Equal(older.CourseId, response.Previous!.CourseId);
        Assert.Equal("Haftalık kısa sınav eklenecek", response.Previous.Measures);
        Assert.Equal(before.Outcomes.Select(item => item.SuccessRate), response.Previous.Outcomes.Select(item => item.PreviousSuccessRate));
        Assert.Equal(now.Outcomes.Select(item => item.SuccessRate), response.Previous.Outcomes.Select(item => item.CurrentSuccessRate));
        Assert.Null((await service.GetEvaluationAsync(older.CourseId, default))!.Previous);
        var file = (await service.ExportAsync(newer.CourseId, ReportFormat.Docx, true, default))!;
        var text = WordText(file.Content);
        Assert.Contains("Haftalık kısa sınav eklenecek", text);
        var row = WordRows(file.Content).Last(item => item[0] == now.Outcomes[0].Code);
        Assert.Equal(ReportCells.Percent(before.Outcomes[0].SuccessRate).Text, row[3]);
        Assert.Equal(ReportCells.Percent(now.Outcomes[0].SuccessRate).Text, row[4]);
    }

    [Theory]
    [InlineData(TermStatus.Closed)]
    [InlineData(TermStatus.Archived)]
    public async Task Y5_34_CourseNoteLockedInClosedTerm(TermStatus status)
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture, "2023-2024", Answers);
        var service = Service(fixture, fixture.Instructor);
        await service.SaveEvaluationAsync(offering.CourseId, new SaveCourseEvaluationRequest { Measures = "İlk metin" }, default);
        var term = await fixture.Context.Terms.SingleAsync(item => item.Id == offering.TermId);
        term.Status = status;
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveEvaluationAsync(offering.CourseId, new SaveCourseEvaluationRequest { Measures = "Yeni metin" }, default));
        var response = (await service.GetEvaluationAsync(offering.CourseId, default))!;

        Assert.Equal("İlk metin", response.Measures);
        Assert.True(response.IsLocked);
        Assert.False(response.CanEdit);
    }

    [Fact]
    public async Task Y5_34_CourseNoteRequiresAccess()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var offering = await PrepareAsync(fixture, "2023-2024", Answers);
        var outsider = Service(fixture, fixture.Outsider);

        Assert.Null(await outsider.GetEvaluationAsync(offering.CourseId, default));
        Assert.Null(await outsider.SaveEvaluationAsync(offering.CourseId, new SaveCourseEvaluationRequest { Measures = "Yetkisiz" }, default));
        Assert.Null(await outsider.ExportAsync(offering.CourseId, ReportFormat.Pdf, true, default));
        Assert.Empty(fixture.Context.CourseEvaluations);
    }

    [Fact]
    public async Task Y5_28_CourseFileNeedsCompletedExam()
    {
        await using var fixture = await ScoringFixture.CreateAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, fixture.Instructor).ExportAsync(fixture.CourseId, ReportFormat.Pdf, true, default));

        Assert.Contains("Tamamlanmış sınavı olmayan ders", exception.Message);
    }

    private static async Task<Offering> PrepareAsync(ScoringFixture fixture, string year, string[] answers)
    {
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        return await AddOfferingAsync(fixture, year, answers, version, ExamType.Midterm, ExamType.Final);
    }

    private static CourseFileService Service(ScoringFixture fixture, ICurrentUser user)
    {
        return new CourseFileService(fixture.Context, new AccessPolicy(fixture.Context, user), new AuditLog(fixture.Context, user));
    }
}
