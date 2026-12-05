// T6-04: soru bankasının listeleme, metin geçmişi, madde değeri eşitliği, süzme ve erişim kurallarını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.QuestionBank;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.ArchiveFixture;

namespace SDS.Tests;

public sealed class QuestionBankServiceTests
{
    [Fact]
    public async Task Y5_36_BankListsCompletedExamQuestions()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "AABB"], version, ExamType.Midterm, ExamType.Final);
        var midterm = offering.ExamIds[0];
        await ApproveAsync(fixture, midterm, (1, "Yığın nedir?"), (2, "Kuyruk nedir?"), (3, null));
        var cancelled = await fixture.Context.BookletQuestions.SingleAsync(item => item.ExamBooklet.ExamAnswerKey.ExamId == midterm && item.DisplayQuestionNumber == 4);
        cancelled.Status = ExamQuestionStatus.Cancelled;
        await fixture.Context.SaveChangesAsync();

        var response = (await Bank(fixture).GetAsync(new QuestionBankQuery(), default))!;

        Assert.Equal(8, response.TotalCount);
        Assert.DoesNotContain(response.Items, item => item.ExamId == fixture.ExamId);
        var first = response.Items.Single(item => item.ExamId == midterm && item.QuestionNumber == 1);
        Assert.Equal("Yığın nedir?", first.Text);
        Assert.True(first.HasText);
        Assert.Equal(["A", "B"], first.Options.Select(item => item.Label));
        Assert.Equal(25m, first.Points);
        Assert.Equal("2023-2024 Güz", first.TermName);
        Assert.Equal("Birinci çıktı", Assert.Single(first.Outcomes).Description);
        Assert.False(first.IsCancelled);
        Assert.All(response.Items.Where(item => item.ExamId == midterm && item.QuestionNumber >= 3), item => Assert.False(item.HasText));
        Assert.All(response.Items.Where(item => item.ExamId == offering.ExamIds[1]), item =>
        {
            Assert.Null(item.Text);
            Assert.False(item.HasText);
            Assert.Empty(item.History);
        });
        var removed = response.Items.Single(item => item.ExamId == midterm && item.QuestionNumber == 4);
        Assert.True(removed.IsCancelled);
        Assert.Equal(["A"], removed.CancelledBooklets);
        Assert.Null(removed.CorrectRate);
        Assert.Null(removed.Difficulty);
    }

    [Fact]
    public async Task Y5_36_RepeatedQuestionShowsHistory()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var older = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "AAAA"], version, ExamType.Midterm);
        var newer = await AddOfferingAsync(fixture, "2024-2025", ["BAAA", "AAAA"], version, ExamType.Final);
        await ApproveAsync(fixture, older.ExamIds[0], (1, "İkili ağaç nedir?"), (2, "Yalnız bir kez sorulan"));
        await ApproveAsync(fixture, newer.ExamIds[0], (1, "  ikili   AĞAÇ\nnedir? "));

        var response = (await Bank(fixture).GetAsync(new QuestionBankQuery { Search = "ikili ağaç" }, default))!;

        Assert.Equal(2, response.TotalCount);
        foreach (var item in response.Items)
        {
            Assert.Equal([older.ExamIds[0], newer.ExamIds[0]], item.History.Select(use => use.ExamId));
            Assert.Equal([100m, 50m], item.History.Select(use => use.CorrectRate!.Value));
        }

        var single = (await Bank(fixture).GetAsync(new QuestionBankQuery { Search = "bir kez" }, default))!;
        Assert.Empty(Assert.Single(single.Items).History);
    }

    [Fact]
    public async Task Y5_36_StatisticsEqualAnalysis()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var answers = Enumerable.Range(0, 24).Select(index => index % 2 == 0 ? "AAAA" : index % 3 == 0 ? "ABBB" : "BB A").ToList();
        var offering = await AddOfferingAsync(fixture, "2023-2024", answers, version, ExamType.Midterm);

        var response = (await Bank(fixture).GetAsync(new QuestionBankQuery(), default))!;
        var analysis = (await new AnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(offering.ExamIds[0], null, default))!;

        Assert.Equal(analysis.Questions.Count, response.Items.Count);
        foreach (var question in analysis.Questions)
        {
            var item = response.Items.Single(entry => entry.QuestionNumber == question.QuestionNumber);
            Assert.Equal(question.ParticipatingCount, item.ParticipatingCount);
            Assert.Equal(question.SuccessRate, item.SuccessRate);
            Assert.Equal(question.CorrectRate, item.CorrectRate);
            Assert.Equal(question.Difficulty, item.Difficulty);
            Assert.Equal(question.DifficultyLevel, item.DifficultyLevel);
            Assert.Equal(question.Discrimination, item.Discrimination);
            Assert.Equal(question.DiscriminationNote, item.DiscriminationNote);
            Assert.Equal(question.Points, item.Points);
        }

        Assert.NotNull(response.Items[0].Discrimination);
    }

    [Fact]
    public async Task Y5_36_BankFiltersAndPages()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AABB", "AABB"], version, ExamType.Midterm);
        await ApproveAsync(fixture, offering.ExamIds[0], (1, "Birinci soru"), (3, "Üçüncü soru"));
        var catalogCourseId = await CatalogCourseIdAsync(fixture);
        var second = version.Outcomes.Single(item => item.Description == "İkinci çıktı").Id;
        var bank = Bank(fixture);

        var byOutcome = (await bank.GetAsync(new QuestionBankQuery { CatalogCourseId = catalogCourseId, OutcomeId = second }, default))!;
        var easy = (await bank.GetAsync(new QuestionBankQuery { DifficultyLevel = 1 }, default))!;
        var hard = (await bank.GetAsync(new QuestionBankQuery { DifficultyLevel = 5, Search = "üçüncü" }, default))!;
        var byOption = (await bank.GetAsync(new QuestionBankQuery { Search = "seçenek 3b" }, default))!;
        var page = (await bank.GetAsync(new QuestionBankQuery { Page = 2, PageSize = 3 }, default))!;

        Assert.Equal([3, 4], byOutcome.Items.Select(item => item.QuestionNumber));
        Assert.Equal([1, 2], easy.Items.Select(item => item.QuestionNumber));
        Assert.Equal(3, Assert.Single(hard.Items).QuestionNumber);
        Assert.Equal(3, Assert.Single(byOption.Items).QuestionNumber);
        Assert.Equal(4, page.TotalCount);
        Assert.Equal(4, Assert.Single(page.Items).QuestionNumber);
        Assert.Equal(catalogCourseId, Assert.Single(page.Courses).CatalogCourseId);
        Assert.Equal(2, page.Outcomes.Count);
    }

    [Fact]
    public async Task Y5_37_BankHidesInaccessibleCourses()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA"], version, ExamType.Midterm);
        var catalogCourseId = await CatalogCourseIdAsync(fixture);
        var outsider = new QuestionBankService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider));

        var hidden = (await outsider.GetAsync(new QuestionBankQuery(), default))!;

        Assert.Empty(hidden.Items);
        Assert.Empty(hidden.Courses);
        Assert.Empty(hidden.Outcomes);
        Assert.Equal(0, hidden.TotalCount);
        Assert.Null(await outsider.GetAsync(new QuestionBankQuery { CatalogCourseId = catalogCourseId }, default));

        fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = fixture.CourseId, UserId = fixture.OutsiderId, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        var visible = (await outsider.GetAsync(new QuestionBankQuery { CatalogCourseId = catalogCourseId }, default))!;

        Assert.All(visible.Items, item => Assert.Equal(offering.CourseId, item.CourseId));
        Assert.Equal(4, visible.TotalCount);
        var json = JsonSerializer.Serialize(visible);
        Assert.DoesNotContain("Gizliad", json);
        Assert.DoesNotContain("200000001", json);
        Assert.DoesNotContain(AbsentNumber, json);
    }

    private static QuestionBankService Bank(ScoringFixture fixture)
    {
        return new QuestionBankService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
    }

    private static async Task ApproveAsync(ScoringFixture fixture, Guid examId, params (int Number, string? Text)[] questions)
    {
        var paper = new QuestionPaperVersion { Id = Guid.NewGuid(), ExamId = examId, VersionNo = 1, FileName = "soru.pdf", Format = QuestionPaperFormat.Pdf, SizeBytes = 1, Content = [1], IsParseable = true, UploadedAt = DateTime.UtcNow };
        var approved = questions
            .Select(item => new ApprovedQuestion(item.Number, item.Text, new List<ParsedPaperOption> { new("A", $"Seçenek {item.Number}A"), new("B", $"Seçenek {item.Number}B") }, "A", null))
            .ToList();
        var approval = new QuestionPaperApproval { Id = Guid.NewGuid(), QuestionPaperVersionId = paper.Id, QuestionsJson = JsonSerializer.Serialize(approved, new JsonSerializerOptions(JsonSerializerDefaults.Web)), ApprovedAt = DateTime.UtcNow };
        fixture.Context.AddRange(paper, approval);
        await fixture.Context.SaveChangesAsync();
    }
}
