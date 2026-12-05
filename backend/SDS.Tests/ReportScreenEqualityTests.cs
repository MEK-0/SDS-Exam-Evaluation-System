// KK9: Excel, PDF ve Word dosyalarındaki değerlerin ekran API yanıtıyla aynı olduğunu doğrular.
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.Analysis;
using SDS.Application.Grades;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using Xunit;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class ReportScreenEqualityTests
{
    [Fact]
    public async Task KK9_Y5_33_ExamExcelEqualsScreen()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);
        var screen = (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;

        var bytes = (await fixture.Analysis.ExportAsync(fixture.ExamId, default))!;

        using var workbook = Workbook(bytes);
        Assert.Equal(["Analiz", "Liste", "Soru Analizi", "Öğrenme Çıktıları"], workbook.Worksheets.Select(item => item.Name));
        var overview = workbook.Worksheet("Analiz");
        var summary = screen.Summary;
        Assert.Equal(66.67m, AnalysisRounding.Round(summary.Average!.Value));
        Assert.Equal(AnalysisRounding.Round(summary.Average!.Value), NumberBeside(overview, "Ortalama (0–15 dahil)"));
        Assert.Equal(summary.AverageExcludingLowScores!.Value, NumberBeside(overview, "Ortalama (0–15 hariç)"));
        Assert.Equal(AnalysisRounding.Round(summary.Median!.Value), NumberBeside(overview, "Medyan"));
        Assert.Equal(AnalysisRounding.Round(summary.StandardDeviation!.Value), NumberBeside(overview, "Standart Sapma"));
        Assert.Equal(summary.Minimum!.Value, NumberBeside(overview, "En Düşük"));
        Assert.Equal(summary.Maximum!.Value, NumberBeside(overview, "En Yüksek"));
        Assert.Equal(summary.TotalStudents, NumberBeside(overview, "Öğrenci Sayısı"));
        Assert.Equal(summary.ParticipatingStudents, NumberBeside(overview, "Notlandırılan Öğrenci"));
        Assert.Equal(1, NumberBeside(overview, "Girmeyen Öğrenci"));
        Assert.Equal(summary.PassedCount!.Value, NumberBeside(overview, "Geçen Öğrenci"));
        Assert.Equal(summary.SuccessThreshold!.Value, NumberBeside(overview, "Geçme Sınırı"));
        Assert.Equal(summary.SuccessRate!.Value, NumberBeside(overview, "Geçme Oranı") * 100m);
        foreach (var range in screen.ScoreRanges!)
        {
            var row = RowStartingWith(overview, range.Label);
            Assert.Equal(range.Count, row.Cell(2).GetValue<int>());
            Assert.Equal(range.Percentage, row.Cell(3).GetValue<decimal>() * 100m);
        }
        foreach (var letter in screen.LetterDistribution!) Assert.Equal(letter.Count, RowStartingWith(overview, letter.Letter).Cell(2).GetValue<int>());
        var list = workbook.Worksheet("Liste");
        foreach (var student in screen.Students)
        {
            var row = list.RowsUsed().Single(item => item.Cell(2).GetString() == student.StudentNumber);
            Assert.Equal(student.StudentName, row.Cell(3).GetString());
            if (student.Score.HasValue) Assert.Equal(student.Score.Value, row.Cell(4).GetValue<decimal>());
            else Assert.Equal(student.Status, row.Cell(4).GetString());
        }
        var questions = workbook.Worksheet("Soru Analizi");
        foreach (var (question, index) in screen.Questions.Select((item, index) => (item, index)))
        {
            var row = questions.Row(index + 2);
            Assert.Equal(question.SuccessRate, row.Cell(2).GetValue<decimal>() * 100m);
            Assert.Equal(question.CorrectCount, row.Cell(3).GetValue<int>());
            Assert.Equal(question.WrongCount!.Value, row.Cell(7).GetValue<int>());
            Assert.Equal(question.BlankCount!.Value, row.Cell(8).GetValue<int>());
            Assert.Equal(question.Difficulty!.Value, row.Cell(9).GetValue<decimal>());
            Assert.Equal(question.DiscriminationNote, row.Cell(11).GetString());
            Assert.Equal(question.MeanPoints!.Value, RowStartingWith(overview, "Sınıf Ort.").Cell(index + 2).GetValue<decimal>());
            Assert.Equal(question.DifficultyLevel!.Value, RowStartingWith(overview, "Zor. Der.").Cell(index + 2).GetValue<int>());
            Assert.Equal(question.Points!.Value, RowStartingWith(overview, "Puanı").Cell(index + 2).GetValue<decimal>());
        }
        var outcome = Assert.Single(screen.LearningOutcomes);
        var outcomeRow = workbook.Worksheet("Öğrenme Çıktıları").Row(2);
        Assert.Equal(outcome.RoundedSuccessRate!.Value, outcomeRow.Cell(4).GetValue<decimal>() * 100m);
        Assert.Equal(outcome.DistributedPoints, outcomeRow.Cell(5).GetValue<decimal>());
        Assert.Equal(outcome.Status, outcomeRow.Cell(6).GetString());
    }

    [Fact]
    public async Task KK9_GradeListExcelEqualsScreen()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture, complete: false);
        var screen = (await fixture.Grades.GetAsync(fixture.ExamId, default))!;

        var file = (await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default))!;

        using var workbook = Workbook(file.Content);
        var sheet = workbook.Worksheet("Not Listesi");
        foreach (var student in screen.Rows)
        {
            var row = RowStartingWith(sheet, student.StudentNumber);
            Assert.Equal(student.StudentName, row.Cell(2).GetString());
            AssertNumber(student.RawScore, row.Cell(3).GetString());
            AssertNumber(student.ScaledScore, row.Cell(4).GetString());
            AssertNumber(student.AdjustmentAmount, row.Cell(5).GetString());
            AssertNumber(student.AdjustedScore, row.Cell(6).GetString());
            Assert.Equal(student.LetterGrade ?? ReportCells.Missing, row.Cell(7).GetString());
        }
        Assert.Equal("Taslak", RowStartingWith(sheet, "Sınav Durumu").Cell(2).GetString());
    }

    [Fact]
    public async Task R14_8_GradeListIsXlsx()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture, complete: false);

        var file = (await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormats.Parse(null), default))!;

        Assert.EndsWith(".xlsx", file.FileName);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        using var workbook = Workbook(file.Content);
        var sheet = workbook.Worksheet(1);
        var header = RowStartingWith(sheet, "Öğrenci No");
        Assert.Equal(["Öğrenci No", "Ad Soyad", "Ham Puan", "100'lük", "Eklemeler", "Nihai Not", "Harf", "Durum"], header.CellsUsed().Select(cell => cell.GetString()));
        var number = RowStartingWith(sheet, "100000001").Cell(1);
        Assert.Equal(ClosedXML.Excel.XLDataType.Text, number.DataType);
        Assert.Equal("Sınava girmedi", RowStartingWith(sheet, "100000004").Cell(8).GetString());
    }

    [Fact]
    public async Task KK9_TermExcelEqualsScreen()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Final, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));
        var screen = (await fixture.TermReport.GetAsync(fixture.CourseId, default))!;

        var bytes = (await fixture.TermReport.ExportAsync(fixture.CourseId, default))!;

        using var workbook = Workbook(bytes);
        var sheet = workbook.Worksheet(1);
        var summary = screen.Summary;
        Assert.Equal(AnalysisRounding.Round(summary.WeightedAverage!.Value), NumberBeside(sheet, "Ağırlıklı Ortalama"));
        Assert.Equal(summary.Median!.Value, NumberBeside(sheet, "Medyan"));
        Assert.Equal(summary.StandardDeviation!.Value, NumberBeside(sheet, "Standart Sapma"));
        Assert.Equal(summary.Minimum!.Value, NumberBeside(sheet, "En Düşük"));
        Assert.Equal(summary.Maximum!.Value, NumberBeside(sheet, "En Yüksek"));
        Assert.Equal(summary.PassedCount!.Value, NumberBeside(sheet, "Geçen Öğrenci"));
        Assert.Equal(AnalysisRounding.Round(summary.SuccessRate!.Value), NumberBeside(sheet, "Geçme Oranı") * 100m);
        Assert.DoesNotContain(sheet.CellsUsed(), cell => cell.GetString() == "Geçme Sınırı");
        foreach (var student in screen.Students)
        {
            var row = RowStartingWith(sheet, student.StudentNumber);
            var values = row.CellsUsed().Select(cell => cell.GetString()).ToList();
            Assert.Equal(AnalysisRounding.Round(student.WeightedScore!.Value), row.Cell(values.Count - 1).GetValue<decimal>());
            Assert.Contains(student.LetterGrade!, values);
        }
        foreach (var letter in screen.LetterDistribution) Assert.Equal(letter.Count, RowStartingWith(sheet, letter.Letter).Cell(2).GetValue<int>());
    }

    [Fact]
    public async Task KK9_PdfValuesEqualScreen()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);
        var analysis = (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;
        var grades = (await fixture.Grades.GetAsync(fixture.ExamId, default))!;

        var report = (await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default))!;
        var list = (await fixture.Grades.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default))!;

        var text = PdfText(report.Content);
        Assert.Contains($"Ortalama (0–15 dahil) {ReportCells.Format(analysis.Summary.Average!.Value)}", text);
        Assert.Contains($"Medyan {ReportCells.Format(analysis.Summary.Median!.Value)}", text);
        Assert.Contains($"Geçme Oranı %{ReportCells.Format(analysis.Summary.SuccessRate!.Value)}", text);
        Assert.Contains($"%{ReportCells.Format(Assert.Single(analysis.LearningOutcomes).RoundedSuccessRate!.Value)}", text);
        Assert.Equal("application/pdf", report.ContentType);
        var listText = PdfText(list.Content);
        foreach (var student in grades.Rows.Where(item => item.Status == GradeStatus.Graded))
        {
            var expected = string.Join(" ", student.StudentNumber, student.StudentName, ReportCells.Format(student.RawScore!.Value), ReportCells.Format(student.ScaledScore!.Value), ReportCells.Format(student.AdjustmentAmount), ReportCells.Format(student.AdjustedScore!.Value), student.LetterGrade);
            Assert.Contains(expected, listText);
        }
    }

    [Fact]
    public async Task KK9_WordValuesEqualScreen()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Final, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));
        var screen = (await fixture.TermReport.GetAsync(fixture.CourseId, default))!;

        var file = (await fixture.TermReport.ExportAsync(fixture.CourseId, ReportFormat.Docx, default))!;

        AssertValidWord(file.Content);
        var rows = WordRows(file.Content);
        Assert.Contains(rows, row => row.SequenceEqual(["Ağırlıklı Ortalama", ReportCells.Format(screen.Summary.WeightedAverage!.Value)]));
        Assert.Contains(rows, row => row.SequenceEqual(["Geçme Oranı", $"%{ReportCells.Format(screen.Summary.SuccessRate!.Value)}"]));
        foreach (var student in screen.Students)
        {
            var row = rows.Single(item => item.Count > 0 && item[0] == student.StudentNumber);
            Assert.Equal(student.StudentName, row[1]);
            Assert.Equal(ReportCells.Format(student.WeightedScore!.Value), row[^2]);
            Assert.Equal(student.LetterGrade, row[^1]);
        }
    }

    [Theory]
    [InlineData(ReportFormat.Pdf)]
    [InlineData(ReportFormat.Docx)]
    public async Task Y5_31_ExamAndGradeListAndTermRenderInEveryFormat(ReportFormat format)
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await PrepareExamAsync(fixture);

        var report = (await fixture.Analysis.ExportAsync(fixture.ExamId, format, default))!;
        var list = (await fixture.Grades.ExportAsync(fixture.ExamId, format, default))!;

        foreach (var file in new[] { report, list })
        {
            Assert.EndsWith($".{format.ToString().ToLowerInvariant()}", file.FileName);
            var text = format == ReportFormat.Pdf ? PdfText(file.Content) : WordText(file.Content);
            Assert.Contains(TurkishName, text);
            if (format == ReportFormat.Docx) AssertValidWord(file.Content);
        }
        var reportText = format == ReportFormat.Pdf ? PdfText(report.Content) : WordText(report.Content);
        var order = new[] { "Ders Bilgileri", "Puan Aralıkları", "Öğrenim Çıktıları", "İlişkilendirilmesi", "Soru Bilgileri", "Öğrenci Soru Puanları" }
            .Select(item => reportText.IndexOf(item, StringComparison.Ordinal))
            .ToList();
        Assert.All(order, item => Assert.True(item >= 0));
        Assert.Equal(order.OrderBy(item => item), order);
    }

    private static void AssertNumber(decimal? expected, string actual)
    {
        if (!expected.HasValue)
        {
            Assert.Equal(ReportCells.Missing, actual);
            return;
        }
        Assert.Equal(AnalysisRounding.Round(expected.Value), decimal.Parse(actual.Replace(',', '.'), CultureInfo.InvariantCulture));
    }
}
