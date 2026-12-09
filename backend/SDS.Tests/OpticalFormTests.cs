// Boş optik form yerleşiminin çakışmasızlığını, soru sayısı sınırını, erişimi ve PDF çıktısını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.OpticalForms;
using SDS.Domain.Entities;
using SDS.Infrastructure.Reports;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

public sealed class OpticalFormTests
{
    [Theory]
    [InlineData(25)]
    [InlineData(40)]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(21)]
    public void IP6_Layout_NothingOverlapsAndEverythingStaysOnPage(int questionCount)
    {
        var geometry = OpticalFormLayout.Create(questionCount, true);
        var elements = OpticalFormLayout.AllElements(geometry);

        Assert.All(elements, item => Assert.True(item.IsInside(geometry.Page)));
        for (var first = 0; first < elements.Count; first++)
        {
            for (var second = first + 1; second < elements.Count; second++)
            {
                Assert.False(elements[first].Overlaps(elements[second]), $"{elements[first]} ile {elements[second]} çakışıyor.");
            }
        }
    }

    [Fact]
    public void IP6_Layout_BubbleCountsAndColumnsFollowQuestionCount()
    {
        var geometry = OpticalFormLayout.Create(25, true);

        Assert.Equal(25 * 5, geometry.Bubbles.Count(item => item.Kind == FormBubbleKind.Answer));
        Assert.Equal(100, geometry.Bubbles.Count(item => item.Kind == FormBubbleKind.StudentDigit));
        Assert.Equal(OpticalFormLayout.StudentNumberDigits, geometry.StudentNumberWriteBoxes.Count);
        Assert.Equal(3, geometry.Bubbles.Count(item => item.Kind == FormBubbleKind.ExamType));
        Assert.Equal(2, geometry.Bubbles.Count(item => item.Kind == FormBubbleKind.Booklet));
        Assert.Equal(4, geometry.CornerMarks.Count);
        var firstColumn = geometry.QuestionNumbers.Where(item => item.Key <= 20).Select(item => item.Value.X).Distinct();
        var secondColumn = geometry.QuestionNumbers.Where(item => item.Key > 20).Select(item => item.Value.X).Distinct();
        Assert.Single(firstColumn);
        Assert.Single(secondColumn);
        Assert.True(secondColumn.Single() > firstColumn.Single());
        Assert.Equal(2, OpticalFormLayout.Create(40, false).QuestionNumbers.Values.Select(item => item.X).Distinct().Count());
        Assert.Equal(1, OpticalFormLayout.Create(20, false).QuestionNumbers.Values.Select(item => item.X).Distinct().Count());
    }

    [Fact]
    public void IP6_Layout_BookletBubblesAreOmittedWhenNotRequested()
    {
        var geometry = OpticalFormLayout.Create(25, false);

        Assert.DoesNotContain(geometry.Bubbles, item => item.Kind == FormBubbleKind.Booklet);
        Assert.Null(geometry.BookletTitle);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(41)]
    [InlineData(-3)]
    public async Task IP6_QuestionCountOutsideRangeIsRejectedWithArgumentException(int count)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(AccessRole.Responsible);
        var service = host.Service<IOpticalFormService>();

        Assert.Throws<ArgumentException>(() => OpticalFormLayout.Create(count, false));
        Assert.Throws<ArgumentException>(() => service.GenerateBlank(count, false));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GenerateForExamAsync(host.Fixture.ExamId, count, false, default));
    }

    [Fact]
    public async Task IP6_BlankFormIsOnePageWithRequiredLabels()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(AccessRole.NonStaffInstructor);

        var file = host.Service<IOpticalFormService>().GenerateBlank(null, false);

        Assert.Equal("application/pdf", file.ContentType);
        Assert.NotEmpty(file.Content);
        using var document = PdfDocument.Open(file.Content);
        Assert.Equal(1, document.NumberOfPages);
        var page = document.GetPage(1);
        Assert.True(page.Height > page.Width);
        var text = string.Join(" ", page.GetWords().Select(item => item.Text));
        foreach (var label in new[] { "SELÇUK", "ÖĞRENCİ", "SINAV", "CEVAPLAR", "Adı", "İmza", "Vize", "Final", "Bütünleme", "DOLDURMA", "Doğru" }) Assert.Contains(label, text);
        Assert.DoesNotContain("KİTAPÇIK", text);
        Assert.DoesNotContain(page.GetWords(), word => word.Text == "26");
        Assert.Contains(page.GetWords(), word => word.Text == "25");
    }

    [Fact]
    public async Task IP6_BookletTitleAppearsWhenRequestedAndFortyQuestionsFitOnePage()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(AccessRole.Responsible);

        var file = host.Service<IOpticalFormService>().GenerateBlank(40, true);

        using var document = PdfDocument.Open(file.Content);
        Assert.Equal(1, document.NumberOfPages);
        var words = document.GetPage(1).GetWords().Select(item => item.Text).ToList();
        Assert.Contains("KİTAPÇIK", words);
        Assert.Contains("40", words);
    }

    [Fact]
    public async Task IP6_ExamFormCarriesCourseHeaderAndDefaultsQuestionCountFromAnswerKey()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var context = host.Context;
        var exam = await context.Exams.Include(item => item.Course).SingleAsync(item => item.Id == host.Fixture.ExamId);
        exam.ExamDate = new DateOnly(2026, 12, 15);
        exam.EvaluationType = EvaluationType.MultipleChoice;
        context.Set<ExamAnswerKey>().Add(new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = exam.Id, QuestionCount = 30, MaximumScore = 100, UpdatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();
        host.As(AccessRole.Responsible);

        var file = await host.Service<IOpticalFormService>().GenerateForExamAsync(exam.Id, null, false, default);

        Assert.NotNull(file);
        using var document = PdfDocument.Open(file!.Content);
        Assert.Equal(1, document.NumberOfPages);
        var words = document.GetPage(1).GetWords().Select(item => item.Text).ToList();
        Assert.Contains(exam.Course.Code, words);
        Assert.Contains("15.12.2026", words);
        Assert.Contains("30", words);
        Assert.DoesNotContain("31", words);
    }

    [Fact]
    public async Task IP6_ExamWithManyBookletsShowsBookletSectionWithoutRequest()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = host.Fixture.ExamId, QuestionCount = 10, MaximumScore = 100, UpdatedAt = DateTime.UtcNow };
        key.Booklets.Add(new ExamBooklet { Id = Guid.NewGuid(), BookletCode = "A", QuestionCount = 10 });
        key.Booklets.Add(new ExamBooklet { Id = Guid.NewGuid(), BookletCode = "B", QuestionCount = 10 });
        host.Context.Set<ExamAnswerKey>().Add(key);
        await host.Context.SaveChangesAsync();
        host.As(AccessRole.Responsible);

        var file = await host.Service<IOpticalFormService>().GenerateForExamAsync(host.Fixture.ExamId, null, false, default);

        using var document = PdfDocument.Open(file!.Content);
        Assert.Contains("KİTAPÇIK", document.GetPage(1).GetWords().Select(item => item.Text));
    }

    [Theory]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.NoRole)]
    [InlineData(AccessRole.OtherDepartmentHead)]
    public async Task IP6_UserWithoutCourseAccessGetsNoExamForm(AccessRole role)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(role);

        var file = await host.Service<IOpticalFormService>().GenerateForExamAsync(host.Fixture.ExamId, 25, false, default);
        var result = await host.Controller<OpticalFormsController>().ForExam(host.Fixture.ExamId, default, 25, false);

        Assert.Null(file);
        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task IP6_OpenEndedExamHasNoOpticalForm()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var exam = await host.Context.Exams.SingleAsync(item => item.Id == host.Fixture.ExamId);
        exam.EvaluationType = EvaluationType.OpenEnded;
        await host.Context.SaveChangesAsync();
        host.As(AccessRole.Responsible);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IOpticalFormService>().GenerateForExamAsync(exam.Id, 25, false, default));
    }

    [Fact]
    public void IP6_EndpointsRequireSignedInUserAndAreGet()
    {
        var controller = typeof(OpticalFormsController);

        Assert.Single(controller.GetCustomAttributes<AuthorizeAttribute>());
        var routes = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(item => item.GetCustomAttributes<HttpGetAttribute>().Single().Template)
            .OrderBy(item => item)
            .ToList();
        Assert.Equal(["exams/{examId:guid}/optical-form", "optical-form/blank"], routes);
        Assert.DoesNotContain(controller.GetMethods(), method => method.GetCustomAttributes<AllowAnonymousAttribute>().Any());
    }

    [Fact]
    public void IP6_RendererAcceptsMarksAndOverlayOnSinglePage()
    {
        var header = new OpticalFormHeader("SELÇUK ÜNİVERSİTESİ", "Teknoloji Fakültesi", "Bilgisayar Mühendisliği", "BLM101", "Programlama", "2026-2027", "Güz", new DateOnly(2026, 12, 15));
        var marks = new Dictionary<int, string> { [1] = "A", [2] = "C", [3] = "BD" };
        var overlay = new Dictionary<int, OpticalAnswerOverlay>
        {
            [1] = new("A", OpticalAnswerStatus.Correct),
            [2] = new("B", OpticalAnswerStatus.Wrong),
            [3] = new("B", OpticalAnswerStatus.Blank),
            [4] = new("E", OpticalAnswerStatus.Cancelled)
        };
        var content = new OpticalFormContent(header, 40, true, "Anonim Öğrenci", "2026000123", OpticalExamKind.Final, "A", marks, overlay);

        var bytes = OpticalFormRenderer.Render(content);

        using var document = PdfDocument.Open(bytes);
        Assert.Equal(1, document.NumberOfPages);
        var words = document.GetPage(1).GetWords().Select(item => item.Text).ToList();
        Assert.Contains("Anonim", words);
        Assert.Contains("BLM101", words);
    }
}
