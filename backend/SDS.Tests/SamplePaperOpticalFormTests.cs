// İP7: örnek kâğıtların optik görünümlü PDF çıktısının işaret, durum, kitapçık anahtarı, kimlik gizleme ve sayfa sayısını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.OpticalForms;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Reports;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

public sealed class SamplePaperOpticalFormTests
{
    private const string Student1 = "300000001";
    private const string Student2 = "300000002";
    private const string Student3 = "300000003";

    private static readonly ReportCourseInfo Course = new("Teknoloji Fakültesi", "Bilgisayar Mühendisliği", "BLM101", "Programlama", "2026-2027", "Güz", []);

    [Fact]
    public async Task IP7_WrongAnswerMarksStudentChoiceAndCorrectChoiceWithWrongStatus()
    {
        await using var fixture = await PrepareAsync();

        var forms = await BuildAsync(fixture, false);

        var lowest = forms[2];
        Assert.Equal("En düşük", lowest.Summary!.Group);
        Assert.Equal("B", lowest.Marks![1]);
        Assert.Equal(OpticalAnswerStatus.Wrong, lowest.Overlay![1].Status);
        Assert.Equal("A", lowest.Overlay[1].CorrectChoices);
        Assert.Equal(0, lowest.Summary.Correct);
        Assert.Equal(4, lowest.Summary.Wrong);
    }

    [Fact]
    public async Task IP7_BlankQuestionHasBlankStatusAndNoMark()
    {
        await using var fixture = await PrepareAsync();

        var forms = await BuildAsync(fixture, false);

        var median = forms[1];
        Assert.Equal(OpticalAnswerStatus.Blank, median.Overlay![3].Status);
        Assert.False(median.Marks!.ContainsKey(3));
        Assert.Equal(1, median.Summary!.Blank);
        Assert.Equal(3, median.Summary.Correct);
    }

    [Fact]
    public async Task IP7_BookletBStudentUsesBookletBKeyInOwnQuestionOrder()
    {
        await using var fixture = await PrepareAsync();

        var forms = await BuildAsync(fixture, false);

        var median = forms[1];
        Assert.Equal("B", median.Booklet);
        Assert.True(median.ShowBooklet);
        Assert.Equal(["B", "C", "D", "E"], Enumerable.Range(1, 4).Select(item => median.Overlay![item].CorrectChoices));
        Assert.Equal(OpticalAnswerStatus.Correct, median.Overlay![1].Status);
        Assert.Equal("A", forms[0].Booklet);
        Assert.Equal(OpticalExamKind.Midterm, median.ExamType);
    }

    [Fact]
    public async Task IP7_ExportHasOnePagePerSelectedStudentAndFillsIdentity()
    {
        await using var fixture = await PrepareAsync();

        var file = (await Service(fixture).ExportSampleOpticalFormsAsync(fixture.ExamId, false, SamplePaperSelector.DefaultPerGroup, default))!;

        using var document = PdfDocument.Open(file.Content);
        Assert.Equal(3, document.NumberOfPages);
        Assert.Equal("application/pdf", file.ContentType);
        var first = string.Join(" ", document.GetPage(1).GetWords().Select(item => item.Text));
        Assert.Contains($"Öğrenci {Student1}", first);
        Assert.Contains("En yüksek", first);
        Assert.Contains("Nihai", first);
        Assert.Contains("Boş", document.GetPage(2).GetWords().Select(item => item.Text));
    }

    [Fact]
    public async Task IP7_AnonymousExportHidesNameAndNumber()
    {
        await using var fixture = await PrepareAsync();

        var file = (await Service(fixture).ExportSampleOpticalFormsAsync(fixture.ExamId, true, SamplePaperSelector.DefaultPerGroup, default))!;

        using var document = PdfDocument.Open(file.Content);
        var text = string.Join(" ", document.GetPages().SelectMany(page => page.GetWords()).Select(item => item.Text));
        Assert.Equal(3, document.NumberOfPages);
        foreach (var number in new[] { Student1, Student2, Student3 }) Assert.DoesNotContain(number, text + file.FileName);
        Assert.Contains("Öğrenci 1", text);
        Assert.Contains("Öğrenci 3", text);
    }

    [Fact]
    public async Task IP7_OpenEndedExamHasNoOpticalPaperAndOutsiderGetsNull()
    {
        await using var fixture = await PrepareAsync();
        var outsider = new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider));

        Assert.Null(await outsider.ExportSampleOpticalFormsAsync(fixture.ExamId, true, SamplePaperSelector.DefaultPerGroup, default));
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.EvaluationType = EvaluationType.OpenEnded;
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture).ExportSampleOpticalFormsAsync(fixture.ExamId, true, SamplePaperSelector.DefaultPerGroup, default));
    }

    [Fact]
    public void IP7_CancelledAndMultiAcceptedQuestionsAreRepresented()
    {
        var answers = new List<SampleAnswer>
        {
            new(1, "A", "A,B", 25, 25, null, 1, true, false, false),
            new(2, "C", "A,B", 0, 25, null, 2, false, false, false),
            new(3, "Boş", "C", 0, 25, null, 3, false, true, false),
            new(4, "D", "E", null, null, "İptal", 4, false, false, true)
        };
        var samples = Samples([new SamplePaper("En yüksek", "1", "Anonim Öğrenci", null, 25, answers, 25)]);

        var form = SamplePaperOpticalFormBuilder.Build(samples, Course, false, true).Single();

        Assert.Equal("AB", form.Overlay![2].CorrectChoices);
        Assert.Equal(OpticalAnswerStatus.Correct, form.Overlay[1].Status);
        Assert.Equal(OpticalAnswerStatus.Cancelled, form.Overlay[4].Status);
        Assert.Equal((1, 1, 1), (form.Summary!.Correct, form.Summary.Wrong, form.Summary.Blank));
        Assert.True(form.Summary.OpticalOnly);
        Assert.False(form.ShowBooklet);
        var bytes = OpticalFormRenderer.Render(form);
        using var document = PdfDocument.Open(bytes);
        var words = document.GetPage(1).GetWords().Select(item => item.Text).ToList();
        Assert.Equal(1, document.NumberOfPages);
        Assert.Contains("Boş", words);
        Assert.True(words.Count(item => item == "İptal") >= 2);
    }

    [Fact]
    public void IP7_MoreThanFortyQuestionsIsRejected()
    {
        var answers = Enumerable.Range(1, 41).Select(item => new SampleAnswer(item, "A", "A", 1, 1, null, item, true, false, false)).ToList();
        var samples = Samples([new SamplePaper("En yüksek", "1", "Anonim", null, 100, answers, 100)]);

        Assert.Throws<InvalidOperationException>(() => SamplePaperOpticalFormBuilder.Build(samples, Course, true, false));
    }

    private static SamplePapersResponse Samples(IReadOnlyList<SamplePaper> papers)
    {
        return new SamplePapersResponse(Guid.NewGuid(), Guid.NewGuid(), Course.CourseCode, Course.CourseName, ExamType.Midterm, "Vize", new DateOnly(2026, 12, 15), papers, null);
    }

    private static CourseReportService Service(ScoringFixture fixture)
    {
        return new CourseReportService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
    }

    private static async Task<IReadOnlyList<OpticalFormContent>> BuildAsync(ScoringFixture fixture, bool anonymous)
    {
        var samples = (await Service(fixture).GetSamplePapersAsync(fixture.ExamId, SamplePaperSelector.DefaultPerGroup, default))!;
        return SamplePaperOpticalFormBuilder.Build(samples, Course, anonymous, false);
    }

    private static async Task<ScoringFixture> PrepareAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA"), ("B", "BCDE")));
        await fixture.AddStudentAsync(Student1, "A", "AAAA");
        await fixture.AddStudentAsync(Student2, "B", "BC E");
        await fixture.AddStudentAsync(Student3, "A", "BBBB");
        await fixture.CalculateAsync();
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();
        return fixture;
    }
}
