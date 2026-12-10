// Sınav kâğıdının kitapçık başına yüklenmesini, listelenmesini ve onaylanmasını; eski kayıtların ilk kitapçığa sayılmasını doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BookletPaperTests
{
    [Fact]
    public async Task M9_6_PaperIsUploadedPerBookletAndListedByBooklet()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);

        var upload = await UploadAsync(service, fixture.ExamId, "B");

        Assert.Equal("B", upload.Paper.BookletCode);
        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Equal(["A", "B"], list.Booklets!.Select(item => item.BookletCode));
        Assert.Equal([0, 1], list.Booklets!.Select(item => item.PaperCount));
        Assert.All(list.Booklets!, item => Assert.Null(item.Approval));
        Assert.True(list.Booklets!.Single(item => item.BookletCode == "A").IsReference);
    }

    [Fact]
    public async Task M9_6_LegacyPaperWithoutBookletCountsForFirstBooklet()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);

        var upload = await UploadAsync(service, fixture.ExamId, null);
        await service.ApproveAsync(fixture.ExamId, upload.Paper.Id, Approval(), default);

        var stored = await fixture.Context.QuestionPaperVersions.SingleAsync();
        Assert.Null(stored.BookletCode);
        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Equal("A", list.Papers.Single().BookletCode);
        Assert.Equal([1, 0], list.Booklets!.Select(item => item.PaperCount));
        Assert.NotNull(list.Booklets!.Single(item => item.BookletCode == "A").Approval);
        Assert.Null(list.Booklets!.Single(item => item.BookletCode == "B").Approval);
        Assert.Equal(upload.Paper.Id, list.Approval!.QuestionPaperId);
    }

    [Fact]
    public async Task M9_6_ApprovalIsKeptPerBooklet()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var first = await UploadAsync(service, fixture.ExamId, "A");
        var second = await UploadAsync(service, fixture.ExamId, "B");

        await service.ApproveAsync(fixture.ExamId, first.Paper.Id, Approval(), default);
        var approvedB = await service.ApproveAsync(fixture.ExamId, second.Paper.Id, Approval(), default);

        Assert.Equal("B", approvedB!.BookletCode);
        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Equal(first.Paper.Id, list.Booklets!.Single(item => item.BookletCode == "A").Approval!.QuestionPaperId);
        Assert.Equal(second.Paper.Id, list.Booklets!.Single(item => item.BookletCode == "B").Approval!.QuestionPaperId);
        Assert.Equal(first.Paper.Id, list.Approval!.QuestionPaperId);
    }

    [Fact]
    public async Task M9_6_NewerVersionOfOneBookletDoesNotReplaceOtherBookletApproval()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var a = await UploadAsync(service, fixture.ExamId, "A");
        await service.ApproveAsync(fixture.ExamId, a.Paper.Id, Approval(), default);
        var b1 = await UploadAsync(service, fixture.ExamId, "B");
        await service.ApproveAsync(fixture.ExamId, b1.Paper.Id, Approval(), default);
        var b2 = await UploadAsync(service, fixture.ExamId, "B");
        await service.ApproveAsync(fixture.ExamId, b2.Paper.Id, Approval(), default);

        var list = (await service.ListAsync(fixture.ExamId, default))!;

        Assert.Equal(a.Paper.Id, list.Booklets!.Single(item => item.BookletCode == "A").Approval!.QuestionPaperId);
        Assert.Equal(b2.Paper.Id, list.Booklets!.Single(item => item.BookletCode == "B").Approval!.QuestionPaperId);
        Assert.Equal(2, list.Booklets!.Single(item => item.BookletCode == "B").PaperCount);
    }

    [Fact]
    public async Task M9_6_UnknownBookletCodeIsRejected()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);

        await Assert.ThrowsAsync<ArgumentException>(() => UploadAsync(service, fixture.ExamId, "Z"));

        Assert.Empty(fixture.Context.QuestionPaperVersions);
    }

    [Fact]
    public async Task M9_6_BookletCodeWithoutBookletsIsRejectedButSingleBookletUploadWorks()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);

        await Assert.ThrowsAsync<ArgumentException>(() => UploadAsync(service, fixture.ExamId, "A"));
        var plain = await UploadAsync(service, fixture.ExamId, null);

        Assert.Null(plain.Paper.BookletCode);
        Assert.Empty((await service.ListAsync(fixture.ExamId, default))!.Booklets!);
    }

    [Fact]
    public async Task M9_6_OutsiderCannotUploadToBooklet()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Outsider);

        using var stream = new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.pdf"));
        var result = await service.UploadAsync(fixture.ExamId, stream, "soru-kagidi.pdf", default, "B");

        Assert.Null(result);
        Assert.Empty(fixture.Context.QuestionPaperVersions);
    }

    [Fact]
    public async Task M9_6_OutcomeSuggestionUsesReferenceBookletPaper()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var suggestions = new OutcomeSuggestionService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), new FakeAiClient(), new QuestionPaperParser(), fixture.Outcomes, new AuditLog(fixture.Context, fixture.Instructor));

        await UploadAsync(service, fixture.ExamId, "B");
        Assert.False((await suggestions.GetStatusAsync(fixture.ExamId, default))!.HasQuestionPaper);

        await UploadAsync(service, fixture.ExamId, "A");
        Assert.True((await suggestions.GetStatusAsync(fixture.ExamId, default))!.HasQuestionPaper);
    }

    [Fact]
    public async Task M9_6_AiParseWorksForABookletPaper()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        var service = Service(fixture, fixture.Instructor);
        var upload = await UploadAsync(service, fixture.ExamId, "B");
        var ai = new QuestionPaperAiService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), fixture.Instructor, new FakeAiClient { Respond = _ => "{\"questions\":[]}" }, new SDS.Infrastructure.Ai.AiQuestionPaperParser(new FakeAiClient { Respond = _ => "{\"questions\":[]}" }), new AuditLog(fixture.Context, fixture.Instructor));

        var response = await ai.ParseAsync(fixture.ExamId, upload.Paper.Id, default);

        Assert.Equal("sahte-model", response!.Model);
    }

    private static async Task<ScoringFixture> TwoBookletFixtureAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BB")));
        return fixture;
    }

    private static QuestionPaperService Service(ScoringFixture fixture, ICurrentUser user)
    {
        return new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));
    }

    private static async Task<QuestionPaperPreviewResponse> UploadAsync(QuestionPaperService service, Guid examId, string? bookletCode)
    {
        using var stream = new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.pdf"));
        return (await service.UploadAsync(examId, stream, "soru-kagidi.pdf", default, bookletCode))!;
    }

    private static ApproveQuestionPaperRequest Approval()
    {
        return new ApproveQuestionPaperRequest
        {
            Questions = [new ApprovedQuestionInput { Number = 1, Text = "Soru", Answer = "A" }]
        };
    }
}
