// Kitapçık listesinin optik dosyadan gelmesini, kitapçık bazlı onayı, kâğıt silme kurallarını ve 1. adımda onaylanan kâğıtların öneri akışını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BookletPaperFlowTests
{
    [Fact]
    public async Task M9_13_BookletListComesFromTheOpticalFileBeforeTheAnswerKeyExists()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.AddStudentAsync("100", "A", "AB");
        await fixture.AddStudentAsync("101", "B", "BA");
        await fixture.AddStudentAsync("102", "b ", "BA");
        var service = Service(fixture, fixture.Instructor);

        var list = (await service.ListAsync(fixture.ExamId, default))!;

        Assert.Equal(["A", "B"], list.Booklets!.Select(item => item.BookletCode));
        Assert.True(list.Booklets!.First().IsReference);
    }

    [Fact]
    public async Task M9_13_OpticalBookletsAllowUploadingTheSecondBookletPaperWithoutAnAnswerKey()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.AddStudentAsync("100", "A", "AB");
        await fixture.AddStudentAsync("101", "B", "BA");
        var service = Service(fixture, fixture.Instructor);

        var upload = await UploadAsync(service, fixture.ExamId, "B");

        Assert.Equal("B", upload.Paper.BookletCode);
        await Assert.ThrowsAsync<ArgumentException>(() => UploadAsync(service, fixture.ExamId, "C"));
    }

    [Fact]
    public async Task M9_13_WithoutOpticalRecordsTheAnswerKeyBookletsAreUsed()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BB")));

        var list = (await Service(fixture, fixture.Instructor).ListAsync(fixture.ExamId, default))!;

        Assert.Equal(["A", "B"], list.Booklets!.Select(item => item.BookletCode));
    }

    [Fact]
    public async Task M9_13_SingleBookletExamHasOneBookletAndNoCodeOnPapers()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.AddStudentAsync("100", "A", "AB");
        var service = Service(fixture, fixture.Instructor);
        await UploadAsync(service, fixture.ExamId, null);

        var list = (await service.ListAsync(fixture.ExamId, default))!;

        Assert.Single(list.Booklets!);
        Assert.Null(list.Papers.Single().BookletCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task M9_14_EachBookletApprovalKeepsItsOwnAnswersRegardlessOfApprovalOrder(bool reverse)
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paperA = await UploadAsync(service, fixture.ExamId, "A");
        var paperB = await UploadAsync(service, fixture.ExamId, "B");

        if (reverse)
        {
            await service.ApproveAsync(fixture.ExamId, paperB.Paper.Id, Approval("D"), default);
            await service.ApproveAsync(fixture.ExamId, paperA.Paper.Id, Approval("C"), default);
        }
        else
        {
            await service.ApproveAsync(fixture.ExamId, paperA.Paper.Id, Approval("C"), default);
            await service.ApproveAsync(fixture.ExamId, paperB.Paper.Id, Approval("D"), default);
        }

        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Equal("C", list.Booklets!.Single(item => item.BookletCode == "A").Approval!.Questions.Single().Answer);
        Assert.Equal("D", list.Booklets!.Single(item => item.BookletCode == "B").Approval!.Questions.Single().Answer);
        Assert.Equal("C", list.Approval!.Questions.Single().Answer);
    }

    [Fact]
    public async Task M9_14_PaperUploadedWithoutBookletBeforeTheKeyDoesNotOverrideAnotherBookletsApproval()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paperB = await UploadAsync(service, fixture.ExamId, "B");
        await service.ApproveAsync(fixture.ExamId, paperB.Paper.Id, Approval("D"), default);
        var paperA = await UploadAsync(service, fixture.ExamId, "A");
        await service.ApproveAsync(fixture.ExamId, paperA.Paper.Id, Approval("C"), default);

        var list = (await service.ListAsync(fixture.ExamId, default))!;

        Assert.Equal("D", list.Booklets!.Single(item => item.BookletCode == "B").Approval!.Questions.Single().Answer);
        Assert.Equal("C", list.Booklets!.Single(item => item.BookletCode == "A").Approval!.Questions.Single().Answer);
    }

    [Fact]
    public async Task M9_14_AiParseResultStaysWithItsOwnBookletPaper()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paperA = await UploadAsync(service, fixture.ExamId, "A");
        var paperB = await UploadAsync(service, fixture.ExamId, "B");
        fixture.Context.QuestionPaperAiParses.Add(new QuestionPaperAiParse { Id = Guid.NewGuid(), QuestionPaperVersionId = paperB.Paper.Id, ResultJson = "{}", Model = "m", ParsedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();

        var stored = await fixture.Context.QuestionPaperAiParses.Select(item => item.QuestionPaperVersionId).ToListAsync();

        Assert.Equal([paperB.Paper.Id], stored);
        Assert.NotEqual(paperA.Paper.Id, stored.Single());
    }

    [Fact]
    public async Task M9_15_DeletingAnApprovedPaperRemovesItsApprovalAndOtherBookletsStayApproved()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paperA = await UploadAsync(service, fixture.ExamId, "A");
        var paperB = await UploadAsync(service, fixture.ExamId, "B");
        await service.ApproveAsync(fixture.ExamId, paperA.Paper.Id, Approval("C"), default);
        await service.ApproveAsync(fixture.ExamId, paperB.Paper.Id, Approval("D"), default);
        fixture.Context.QuestionPaperAiParses.Add(new QuestionPaperAiParse { Id = Guid.NewGuid(), QuestionPaperVersionId = paperB.Paper.Id, ResultJson = "{}", Model = "m", ParsedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();

        Assert.True(await service.DeleteAsync(fixture.ExamId, paperB.Paper.Id, default));

        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Null(list.Booklets!.Single(item => item.BookletCode == "B").Approval);
        Assert.Equal(0, list.Booklets!.Single(item => item.BookletCode == "B").PaperCount);
        Assert.NotNull(list.Booklets!.Single(item => item.BookletCode == "A").Approval);
        Assert.Empty(fixture.Context.QuestionPaperAiParses);
        Assert.Equal(1, await fixture.Context.QuestionPaperVersions.CountAsync());
        Assert.False(await service.DeleteAsync(fixture.ExamId, paperB.Paper.Id, default));
    }

    [Fact]
    public async Task M9_15_DeletingAPaperClearsPendingSuggestionsButKeepsSavedMappingsAndTheKey()
    {
        await using var rig = await BookletMappingSuggestionTests.Rig.CreateAsync();
        await rig.ApproveAsync("A", BookletMappingSuggestionTests.Reference());
        await rig.ApproveAsync("B", BookletMappingSuggestionTests.Shuffled());
        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
        await rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 1, BookletQuestionNumber = 2 }] }, default);
        var paperB = await rig.Fixture.Context.QuestionPaperVersions.SingleAsync(item => item.BookletCode == "B");
        var papers = Service(rig.Fixture, rig.Fixture.Instructor);

        Assert.True(await papers.DeleteAsync(rig.Fixture.ExamId, paperB.Id, default));

        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);
        Assert.Single(rig.Fixture.Context.BookletQuestionMappings.Where(item => item.ExamId == rig.Fixture.ExamId && item.BookletQuestionNumber == 2));
        Assert.Equal(2, await rig.Fixture.Context.ExamBooklets.CountAsync());
    }

    [Fact]
    public async Task M9_15_DeleteWritesAnAuditEntryWithoutPaperContent()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paper = await UploadAsync(service, fixture.ExamId, "B");

        await service.DeleteAsync(fixture.ExamId, paper.Paper.Id, default);

        var entry = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.QuestionPaperDeleted);
        Assert.Contains("File=soru-kagidi.pdf", entry.OldValue);
        Assert.Contains("Booklet=B", entry.OldValue);
        Assert.Contains("VersionNo=1", entry.OldValue);
        Assert.Null(entry.NewValue);
        Assert.DoesNotContain("%PDF", entry.OldValue);
    }

    [Fact]
    public async Task M9_15_OutsiderCannotDeleteAPaper()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var paper = await UploadAsync(Service(fixture, fixture.Instructor), fixture.ExamId, "A");

        Assert.False(await Service(fixture, fixture.Outsider).DeleteAsync(fixture.ExamId, paper.Paper.Id, default));

        Assert.Single(fixture.Context.QuestionPaperVersions);
    }

    [Fact]
    public async Task M9_15_CompletedExamBlocksDeletingAPaper()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paper = await UploadAsync(service, fixture.ExamId, "A");
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(fixture.ExamId, paper.Paper.Id, default));

        Assert.Single(fixture.Context.QuestionPaperVersions);
    }

    [Fact]
    public async Task M9_15_SubmittedReportBlocksDeletingAPaper()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var paper = await UploadAsync(service, fixture.ExamId, "A");
        fixture.Context.CourseReportSubmissions.Add(new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = fixture.CourseId, Status = ReportSubmissionStatus.Submitted, UpdatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(fixture.ExamId, paper.Paper.Id, default));

        Assert.Single(fixture.Context.QuestionPaperVersions);
    }

    [Fact]
    public async Task M9_16_ApprovingPapersBeforeTheKeyGeneratesSuggestionsWhenTheKeyIsSaved()
    {
        await using var fixture = await TwoBookletOpticalFixtureAsync();
        var generator = new BookletMappingSuggestionService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), new FakeAiClient(), fixture.Outcomes, new AuditLog(fixture.Context, fixture.Instructor));
        var papers = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), fixture.Instructor, new QuestionPaperParser(), new AuditLog(fixture.Context, fixture.Instructor), generator);
        var paperA = await UploadAsync(papers, fixture.ExamId, "A");
        var paperB = await UploadAsync(papers, fixture.ExamId, "B");
        await papers.ApproveAsync(fixture.ExamId, paperA.Paper.Id, Questions(("Bellek nedir ve ne işe yarar", "Yığın", "Öbek", "Kuyruk", "Ağaç", "Çizge")), default);

        var response = await papers.ApproveAsync(fixture.ExamId, paperB.Paper.Id, Questions(("Bellek nedir ve ne işe yarar", "Yığın", "Öbek", "Kuyruk", "Ağaç", "Çizge")), default);

        Assert.Contains("Cevap anahtarı kaydedilince", response!.Suggestion!.Message);
        Assert.Empty(fixture.Context.BookletMappingSuggestions);
        var keys = new AnswerKeyService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), new AuditLog(fixture.Context, fixture.Instructor), fixture.Instructor, generator);
        await keys.UpdateAsync(fixture.ExamId, ScoringFixture.KeyRequest(100, 1, ("A", "A"), ("B", "A")), default);
        Assert.Single(fixture.Context.BookletMappingSuggestions);
    }

    [Fact]
    public async Task M9_16_ApprovingTheSecondPaperWithTheKeyAlreadyDefinedGeneratesSuggestionsImmediately()
    {
        await using var rig = await BookletMappingSuggestionTests.Rig.CreateAsync();
        await rig.Fixture.AddStudentAsync("100", "A", "ABC");
        await rig.Fixture.AddStudentAsync("101", "B", "CAB");

        await rig.ApproveAsync("A", BookletMappingSuggestionTests.Reference());
        await rig.ApproveAsync("B", BookletMappingSuggestionTests.Shuffled());

        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
    }

    [Fact]
    public async Task M9_17_NoteSaysTheExamHasASingleBooklet()
    {
        await using var rig = await BookletMappingSuggestionTests.Rig.CreateAsync(withKey: false);
        await rig.Fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 3, ("A", "ABC")));

        var page = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);

        Assert.Equal("Sınavda tek kitapçık var; eşleme gerekmez.", page!.SuggestionNote);
    }

    private static async Task<ScoringFixture> TwoBookletOpticalFixtureAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.AddStudentAsync("100", "A", "A");
        await fixture.AddStudentAsync("101", "B", "A");
        return fixture;
    }

    private static QuestionPaperService Service(ScoringFixture fixture, ICurrentUser user)
    {
        return new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));
    }

    private static ApproveQuestionPaperRequest Approval(string answer)
    {
        return new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Text = "Soru", Answer = answer }] };
    }

    private static ApproveQuestionPaperRequest Questions(params (string Text, string A, string B, string C, string D, string E)[] items)
    {
        return new ApproveQuestionPaperRequest
        {
            Questions = items.Select((item, index) => new ApprovedQuestionInput
            {
                Number = index + 1,
                Text = item.Text,
                Answer = "A",
                Options = [new() { Label = "A", Text = item.A }, new() { Label = "B", Text = item.B }, new() { Label = "C", Text = item.C }, new() { Label = "D", Text = item.D }, new() { Label = "E", Text = item.E }]
            }).ToList()
        };
    }

    private static async Task<QuestionPaperPreviewResponse> UploadAsync(QuestionPaperService service, Guid examId, string? bookletCode)
    {
        using var stream = new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.pdf"));
        return (await service.UploadAsync(examId, stream, "soru-kagidi.pdf", default, bookletCode))!;
    }
}
