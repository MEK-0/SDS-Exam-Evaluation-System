// Rapor başlığı, formül güvenliği, yazı tipi, büyük rapor, dosya adı ve indirme yetkisi davranışlarını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Infrastructure.Reports;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class ReportRenderingTests
{
    [Fact]
    public async Task Y5_32_HeaderContainsRequiredFields()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);
        var course = await fixture.Context.Courses.AsNoTracking()
            .Include(item => item.Department).ThenInclude(item => item.Faculty)
            .Include(item => item.AcademicYear)
            .SingleAsync(item => item.Id == fixture.CourseId);
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.ExamDate = new DateOnly(2026, 11, 20);
        exam.EvaluationNote = "Düşük başarılı konular tekrar edilecek.";
        await fixture.Context.SaveChangesAsync();

        var bytes = (await fixture.Analysis.ExportAsync(fixture.ExamId, default))!;

        using var workbook = Workbook(bytes);
        var sheet = workbook.Worksheet("Analiz");
        Assert.Equal("T.C.", sheet.Cell(1, 1).GetString());
        Assert.Equal("SELÇUK ÜNİVERSİTESİ", sheet.Cell(2, 1).GetString());
        Assert.EndsWith("BÖLÜMÜ", sheet.Cell(3, 1).GetString());
        Assert.Equal($"{course.Name} DERSİ", sheet.Cell(4, 1).GetString());
        Assert.Equal(ReportFormTemplate.ExamAnalysis.FormName, sheet.Cell(5, 1).GetString());
        Assert.Equal("TF-BM-SBA-01", RowStartingWith(sheet, "Doküman No:").Cell(2).GetString());
        Assert.Equal("17.04.2017", RowStartingWith(sheet, "Revizyon Tarihi:").Cell(2).GetString());
        Assert.Equal("06", RowStartingWith(sheet, "Revizyon No:").Cell(2).GetString());
        string Value(string label) => RowStartingWith(sheet, label).Cell(2).GetString();
        Assert.Equal(course.AcademicYear.Name, Value("Akademik Yıl"));
        Assert.Contains(Value("Dönem"), new[] { "Güz", "Bahar" });
        Assert.Equal(course.Department.Faculty.Name, Value("Fakülte"));
        Assert.Equal(course.Department.Name, Value("Bölüm"));
        Assert.Equal(course.Code, Value("Ders Kodu"));
        Assert.Equal(course.Name, Value("Ders Adı"));
        Assert.Equal("Eğitmen", Value("Öğretim Elemanı"));
        Assert.Equal("Vize", Value("Sınav Türü"));
        Assert.Equal("20.11.2026", Value("Sınav Tarihi"));
        Assert.Matches(@"^\d{2}\.\d{2}\.\d{4}$", Value("Rapor Tarihi"));
        Assert.Contains(sheet.CellsUsed(), cell => cell.GetString() == "Düşük başarılı konular tekrar edilecek.");
        Assert.DoesNotContain(sheet.CellsUsed(), cell => cell.GetString() is "Öğr. Türü" or "Sınıfı");
    }

    [Fact]
    public async Task Y5_32_MissingExamDateIsShownAsDashAndOtherReportsHaveNoDocumentNumber()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);

        var report = (await fixture.Analysis.ExportAsync(fixture.ExamId, default))!;
        var list = (await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default))!;

        using var workbook = Workbook(report);
        Assert.Equal(ReportCells.Missing, RowStartingWith(workbook.Worksheet("Analiz"), "Sınav Tarihi").Cell(2).GetString());
        using var gradeWorkbook = Workbook(list.Content);
        Assert.DoesNotContain(gradeWorkbook.Worksheet(1).CellsUsed(), cell => cell.GetString().StartsWith("Doküman No", StringComparison.Ordinal));
        Assert.Equal(ReportFormTemplate.GradeList.FormName, gradeWorkbook.Worksheet(1).Cell(5, 1).GetString());
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://example.test\")")]
    [InlineData("+1+1")]
    [InlineData("-2+3")]
    [InlineData("@SUM(A1)")]
    public async Task Y5_33_NameStartingWithFormulaCharacterStaysText(string name)
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);
        var student = await fixture.Context.ImportedStudents.SingleAsync(item => item.StudentNumber == "100000002");
        student.FirstName = name;
        student.LastName = string.Empty;
        await fixture.Context.SaveChangesAsync();

        var report = (await fixture.Analysis.ExportAsync(fixture.ExamId, default))!;
        var list = (await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default))!;

        foreach (var content in new[] { report, list.Content })
        {
            using var workbook = Workbook(content);
            var cells = workbook.Worksheets.SelectMany(sheet => sheet.CellsUsed()).ToList();
            Assert.All(cells, cell => Assert.False(cell.HasFormula));
            var match = cells.First(cell => cell.GetString() == name);
            Assert.Equal(XLDataType.Text, match.DataType);
            Assert.True(match.Style.IncludeQuotePrefix);
        }
    }

    [Fact]
    public void Y5_31_PdfEmbedsFontWithTurkishCharacters()
    {
        var bytes = ReportRenderer.Render(Model(TurkishName), ReportFormat.Pdf);

        Assert.Contains(TurkishName, PdfText(bytes));
        using var document = PdfDocument.Open(bytes);
        Assert.All(document.GetPages().SelectMany(page => page.Letters), letter => Assert.Contains("Lato", letter.FontName));
        Assert.Contains("/FontFile", Encoding.Latin1.GetString(bytes));
    }

    [Fact]
    public void Y5_31_MissingGlyphFailsInsteadOfPrintingBlank()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ReportRenderer.Render(Model("漢字"), ReportFormat.Pdf));

        Assert.Contains("PDF", exception.Message);
    }

    [Fact]
    public void Y5_31_LargeReportRenders()
    {
        var model = ExamReportBuilder.Build(LargeInput(100, 300));

        var pdf = ReportRenderer.Render(model, ReportFormat.Pdf);
        var word = ReportRenderer.Render(model, ReportFormat.Docx);
        var excel = ReportRenderer.Render(model, ReportFormat.Xlsx);

        using var document = PdfDocument.Open(pdf);
        var pages = document.GetPages().Select(page => string.Join(" ", page.GetWords().Select(item => item.Text))).ToList();
        Assert.True(pages.Count > 5);
        Assert.All(pages.Where(page => page.Contains("200000150", StringComparison.Ordinal)), page => Assert.Contains("Öğrenci No", page));
        Assert.Contains(pages, page => page.Contains("S100", StringComparison.Ordinal));
        AssertValidWord(word);
        Assert.Contains(WordRows(word), row => row.Contains("S100"));
        using var workbook = Workbook(excel);
        Assert.Contains(workbook.Worksheet("Liste").CellsUsed(), cell => cell.GetString() == "200000299");
    }

    [Theory]
    [InlineData(null, ReportFormat.Xlsx)]
    [InlineData("PDF", ReportFormat.Pdf)]
    [InlineData("docx", ReportFormat.Docx)]
    public void Y5_31_FormatParameterIsParsed(string? value, ReportFormat expected)
    {
        Assert.Equal(expected, ReportFormats.Parse(value));
    }

    [Fact]
    public void Y5_31_UnknownFormatIsRejectedAndFileNameIsSafe()
    {
        Assert.Throws<ArgumentException>(() => ReportFormats.Parse("csv"));
        Assert.Equal("bil-101-butunleme-not-listesi.pdf", ReportFormats.FileName(ReportFormat.Pdf, "BİL/../101", "Bütünleme", "not-listesi"));
    }

    [Theory]
    [InlineData(ReportFormat.Xlsx)]
    [InlineData(ReportFormat.Pdf)]
    [InlineData(ReportFormat.Docx)]
    public async Task Y5_31_OutsiderCannotDownloadReports(ReportFormat format)
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);
        var policy = new AccessPolicy(fixture.Context, fixture.Outsider);
        var grades = new GradeService(fixture.Context, fixture.Outsider, policy, new AuditLog(fixture.Context, fixture.Outsider));

        Assert.Null(await new AnalysisService(fixture.Context, policy).ExportAsync(fixture.ExamId, format, default));
        Assert.Null(await grades.ExportAsync(fixture.ExamId, format, default));
        Assert.Null(await new TermAnalysisService(fixture.Context, policy).ExportAsync(fixture.CourseId, format, default));
    }

    [Fact]
    public async Task Y5_24_ExamReportRequiresCompletedExamButGradeListDoesNot()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture, complete: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default));
        Assert.NotNull(await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default));
    }

    private static ReportModel Model(string text)
    {
        var table = new ReportTable("Tablo", [new ReportColumn("Ad Soyad")], [[ReportCells.Text(text)]]);
        return new ReportModel(new ReportHeader(["Başlık"], []), [new ReportSection("Bölüm", true, [table])]);
    }

    private static ExamReportInput LargeInput(int questionCount, int studentCount)
    {
        var students = Enumerable.Range(0, studentCount)
            .Select(index => new AnalysisStudentResponse(Guid.NewGuid(), $"{200000000 + index}", $"Öğrenci {index}", "Değerlendirildi", 50))
            .ToList();
        var questions = Enumerable.Range(1, questionCount).Select(number => new ReportExamQuestion(number, 1)).ToList();
        var rows = questions
            .Select(item => new QuestionAnalysisResponse(item.Number, 50, studentCount / 2, studentCount, Points: 1, MeanPoints: 0.5m, DifficultyLevel: 3))
            .ToList();
        var responses = questions.ToDictionary(
            item => item.Number,
            item => (IReadOnlyList<ItemResponseInput>)students.Select(student => new ItemResponseInput(student.StudentId, student.StudentNumber, 50, 1, 1, true, false)).ToList());
        var outcome = new LearningOutcomeAnalysisResponse(Guid.NewGuid(), "Çıktı", questions.Select(item => item.Number).ToList(), 50, 100, questions.Select(item => new OutcomeQuestionShareResponse(item.Number, 100)).ToList(), RoundedSuccessRate: 50);
        var analysis = new AnalysisResponse(
            new AnalysisSummaryResponse(studentCount, studentCount, 50, 50, 0, 50, 50, 100, 50, null),
            new AnalysisGeneralResponse("BIL101", "Ders", "Vize", "Çoktan Seçmeli", questionCount, 100),
            students,
            null,
            [],
            rows,
            [],
            [outcome]);
        var course = new ReportCourseInfo("Teknoloji Fakültesi", "Bilgisayar Mühendisliği", "BIL101", "Ders", "2026-2027", "Güz", ["Eğitmen"]);
        return new ExamReportInput(course, analysis, questions, responses, 2, null, null, new DateOnly(2026, 12, 5));
    }
}
