// İkinci kitapçık kâğıdı onaylanınca otomatik eşleme önerisini, yapay zekâ yedeğini, onay/ret akışını ve yetki kurallarını doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AiSuggestions;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BookletMappingSuggestionTests
{
    [Fact]
    public async Task M9_9_SecondPaperApprovalGeneratesSuggestionsAutomatically()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());

        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);
        var approval = await rig.ApproveAsync("B", Shuffled());

        var stored = await rig.Fixture.Context.BookletMappingSuggestions.OrderBy(item => item.BookletQuestionNumber).ToListAsync();
        Assert.Equal([(3, 1), (1, 2), (2, 3)], stored.Select(item => (item.ReferenceQuestionNumber, item.BookletQuestionNumber)));
        Assert.All(stored, item => Assert.Equal(BookletMappingSuggestionSource.Text, item.Source));
        Assert.All(stored, item => Assert.True(item.Confidence > 0.9m));
        Assert.NotNull(stored[0].ChoiceMap);
        Assert.Equal(3, approval.Suggestion!.TextMatched);
        Assert.Equal(0, approval.Suggestion.AiMatched);
        Assert.Equal("B kitapçığı kâğıdı onaylandı: 3 sorudan 3'ü metinle, 0'ı yapay zekâ ile eşleşti. Eşleştirme adımında kontrol edip onaylayın.", approval.Suggestion.Message);
    }

    [Fact]
    public async Task M9_9_FirstPaperAloneGeneratesNoSuggestion()
    {
        await using var rig = await Rig.CreateAsync();

        var approval = await rig.ApproveAsync("A", Reference());

        Assert.Null(approval.Suggestion);
        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);
    }

    [Fact]
    public async Task M9_9_SuggestionsAreNotSavedMappingsUntilApproved()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        Assert.Empty(rig.Fixture.Context.BookletQuestionMappings);
        var page = await rig.Fixture.Outcomes.GetExamPageAsync(rig.Fixture.ExamId, default);
        Assert.Equal(3, page!.Suggestions!.Count);
        Assert.Equal(1, page.BookletMappings.Single().Items.Single(item => item.ReferenceQuestionNumber == 1).BookletQuestionNumber);
    }

    [Fact]
    public async Task M9_9_PageReturnsSideBySideQuestionTexts()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var page = await rig.Fixture.Outcomes.GetExamPageAsync(rig.Fixture.ExamId, default);

        Assert.Equal(6, page!.QuestionTexts!.Count);
        Assert.Contains(page.QuestionTexts, item => item.BookletCode == "A" && item.QuestionNumber == 3 && item.Text.StartsWith("Von Neumann"));
        Assert.Contains(page.QuestionTexts, item => item.BookletCode == "B" && item.QuestionNumber == 1 && item.Text.StartsWith("von neumann"));
    }

    [Fact]
    public async Task M9_9_AiFallbackIsCalledOnlyForUnmatchedQuestions()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Ai.Respond = _ => """{"pairs":[{"bookletQuestionNumber":1,"referenceQuestionNumber":3,"choiceMap":"A>B,B>A,C>C,D>D,E>E","confidence":0.7}]}""";
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[0] = Q(1, "Tamamen farklı biçimde sorulmuş bir bellek sorusu", "x1", "x2", "x3", "x4", "x5");

        var approval = await rig.ApproveAsync("B", booklet);

        var request = Assert.Single(rig.Ai.Requests);
        Assert.Contains("Tamamen farklı", request.Prompt);
        Assert.Contains("Von Neumann", request.Prompt);
        Assert.DoesNotContain("Boru hattı", request.Prompt);
        Assert.DoesNotContain("Önbellek vuruş", request.Prompt);
        Assert.Equal(2, approval.Suggestion!.TextMatched);
        Assert.Equal(1, approval.Suggestion.AiMatched);
        var ai = await rig.Fixture.Context.BookletMappingSuggestions.SingleAsync(item => item.Source == BookletMappingSuggestionSource.Ai);
        Assert.Equal((3, 1, "A>B,B>A,C>C,D>D,E>E"), (ai.ReferenceQuestionNumber, ai.BookletQuestionNumber, ai.ChoiceMap));
        Assert.Contains("1'i yapay zekâ ile", approval.Suggestion.Message);
    }

    [Fact]
    public async Task M9_9_AiIsNotCalledWhenEverythingMatchesByText()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());

        await rig.ApproveAsync("B", Shuffled());

        Assert.Empty(rig.Ai.Requests);
    }

    [Fact]
    public async Task M9_9_AiIsNotCalledWhenItIsNotConfigured()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Ai.IsConfigured = false;
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[0] = Q(1, "Tamamen farklı biçimde sorulmuş bir bellek sorusu", "x1", "x2", "x3", "x4", "x5");

        var approval = await rig.ApproveAsync("B", booklet);

        Assert.Empty(rig.Ai.Requests);
        Assert.Equal(2, approval.Suggestion!.TextMatched);
        Assert.Equal(1, approval.Suggestion.Unmatched);
    }

    [Fact]
    public async Task M9_9_QuestionWithoutOptionPermutationGoesToAiFallback()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Ai.Respond = _ => """{"pairs":[{"bookletQuestionNumber":2,"referenceQuestionNumber":1,"choiceMap":"A>E,B>D,C>A,D>C,E>B","confidence":0.8}]}""";
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[1] = Q(2, "Önbellek vuruş oranı hangi değere en yakındır", "2", "1,05", "0,95", "1", "Bambaşka şık metni");

        var approval = await rig.ApproveAsync("B", booklet);

        var request = Assert.Single(rig.Ai.Requests);
        Assert.Contains("B2 = R1", request.Prompt);
        Assert.Contains("Bambaşka şık metni", request.Prompt);
        Assert.DoesNotContain("Boru hattı", request.Prompt);
        var suggestion = await rig.Fixture.Context.BookletMappingSuggestions.SingleAsync(item => item.BookletQuestionNumber == 2);
        Assert.Equal("A>E,B>D,C>A,D>C,E>B", suggestion.ChoiceMap);
        Assert.Equal(BookletMappingSuggestionSource.Ai, suggestion.Source);
        Assert.Equal(1, approval.Suggestion!.AiMatched);
    }

    [Fact]
    public async Task M9_9_AiSuggestionWithUnknownQuestionOrInvalidChoiceMapIsRejected()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Ai.Respond = _ => """{"pairs":[{"bookletQuestionNumber":1,"referenceQuestionNumber":99,"choiceMap":"A>B,B>A,C>C,D>D,E>E","confidence":0.9},{"bookletQuestionNumber":77,"referenceQuestionNumber":3,"choiceMap":"","confidence":0.9},{"bookletQuestionNumber":1,"referenceQuestionNumber":3,"choiceMap":"A>A,B>A,C>C,D>D,E>E","confidence":0.9}]}""";
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[0] = Q(1, "Tamamen farklı biçimde sorulmuş bir bellek sorusu", "x1", "x2", "x3", "x4", "x5");

        var approval = await rig.ApproveAsync("B", booklet);

        Assert.Equal(0, approval.Suggestion!.AiMatched);
        Assert.DoesNotContain(rig.Fixture.Context.BookletMappingSuggestions, item => item.BookletQuestionNumber == 1);
        Assert.DoesNotContain(rig.Fixture.Context.BookletMappingSuggestions, item => item.BookletQuestionNumber == 77);
    }

    [Fact]
    public async Task M9_9_AiFailureDoesNotBlockApprovalAndKeepsTextSuggestions()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Ai.Failure = new AiClientException(AiFailure.Unavailable, "kapalı");
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[0] = Q(1, "Tamamen farklı biçimde sorulmuş bir bellek sorusu", "x1", "x2", "x3", "x4", "x5");

        var approval = await rig.ApproveAsync("B", booklet);

        Assert.Equal(2, approval.Suggestion!.TextMatched);
        Assert.Equal(2, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
    }

    [Fact]
    public async Task M9_9_AiRequestContainsNoStudentData()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.Fixture.AddStudentAsync("987654321", "B", "AAA");
        await rig.Fixture.AddStudentAsync("987654322", "A", "AAA");
        await rig.ApproveAsync("A", Reference());
        var booklet = Shuffled().ToList();
        booklet[0] = Q(1, "Tamamen farklı biçimde sorulmuş bir bellek sorusu", "x1", "x2", "x3", "x4", "x5");

        await rig.ApproveAsync("B", booklet);

        var request = Assert.Single(rig.Ai.Requests);
        var text = request.SystemInstruction + request.Prompt;
        Assert.DoesNotContain("987654321", text);
        Assert.DoesNotContain("Öğrenci", text);
        Assert.Null(request.Attachment);
    }

    [Fact]
    public async Task M9_9_ReapprovalReplacesPendingSuggestionsButKeepsSavedMappings()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());
        var first = await rig.Fixture.Context.BookletMappingSuggestions.SingleAsync(item => item.BookletQuestionNumber == 1);
        await rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = [Item(first)] }, default);
        Assert.Equal(2, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());

        await rig.ApproveAsync("B", Shuffled());

        var saved = await rig.Fixture.Context.BookletQuestionMappings.SingleAsync();
        Assert.Equal((3, 1), (saved.ReferenceQuestionNumber, saved.BookletQuestionNumber));
        var pending = await rig.Fixture.Context.BookletMappingSuggestions.OrderBy(item => item.BookletQuestionNumber).ToListAsync();
        Assert.Equal([2, 3], pending.Select(item => item.BookletQuestionNumber));
    }

    [Fact]
    public async Task M9_9_ApproveSavesMappingWithChoiceMapAndRemovesSuggestion()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());
        var all = await rig.Fixture.Context.BookletMappingSuggestions.ToListAsync();

        var page = await rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = all.Select(Item).ToList() }, default);

        Assert.Empty(page!.Suggestions!);
        var items = page.BookletMappings.Single().Items;
        Assert.Equal([1, 2, 3], items.Select(item => item.ReferenceQuestionNumber));
        Assert.Equal([2, 3, 1], items.Select(item => item.BookletQuestionNumber));
        Assert.All(items, item => Assert.NotNull(item.ChoiceMap));
        Assert.Equal(3, await rig.Fixture.Context.BookletQuestionMappings.CountAsync());
    }

    [Fact]
    public async Task M9_9_TeacherCanCorrectSuggestionBeforeApproving()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var page = await rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest
        {
            Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 2, BookletQuestionNumber = 3, ChoiceMap = "a>b,b>a,c>c,d>d,e>e" }]
        }, default);

        var saved = await rig.Fixture.Context.BookletQuestionMappings.SingleAsync();
        Assert.Equal("A>B,B>A,C>C,D>D,E>E", saved.ChoiceMap);
        Assert.Equal(2, page!.Suggestions!.Count);
    }

    [Fact]
    public async Task M9_9_ApproveWithInvalidChoiceMapFailsAndSavesNothing()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        await Assert.ThrowsAsync<ArgumentException>(() => rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest
        {
            Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 2, BookletQuestionNumber = 3, ChoiceMap = "A>A,B>A,C>C,D>D,E>E" }]
        }, default));

        Assert.Empty(rig.Fixture.Context.BookletQuestionMappings);
        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
    }

    [Fact]
    public async Task M9_9_ApproveRejectsReferenceBookletAndOutOfRangeQuestions()
    {
        await using var rig = await Rig.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = [new ApproveBookletSuggestionItem { BookletCode = "A", ReferenceQuestionNumber = 1, BookletQuestionNumber = 1 }] }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Suggestions.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 9, BookletQuestionNumber = 1 }] }, default));
    }

    [Fact]
    public async Task M9_9_RejectRemovesOnlyTheChosenSuggestions()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var page = await rig.Suggestions.RejectAsync(rig.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B", BookletQuestionNumbers = [2] }, default);

        Assert.Equal([3, 1], page!.Suggestions!.Select(item => item.BookletQuestionNumber));
        Assert.Empty(rig.Fixture.Context.BookletQuestionMappings);
    }

    [Fact]
    public async Task M9_9_SuggestButtonRegeneratesAndRequiresBothApprovedPapers()
    {
        await using var rig = await Rig.CreateAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Suggestions.SuggestAsync(rig.Fixture.ExamId, default));
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());
        await rig.Suggestions.RejectAsync(rig.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default);
        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);

        var page = await rig.Suggestions.SuggestAsync(rig.Fixture.ExamId, default);

        Assert.Equal(3, page!.Suggestions!.Count);
    }

    [Fact]
    public async Task M9_9_AuditRecordsCountsWithoutContent()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var entry = await rig.Fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.BookletMappingSuggested);

        Assert.Equal("Kitapçık=B;Metin=3;YZ=0;Eşleşmeyen=0", entry.NewValue);
        Assert.DoesNotContain("Neumann", entry.NewValue);
    }

    [Fact]
    public async Task M9_9_ReverseMappingAndManualMappingStillWork()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var reversed = await rig.Fixture.Outcomes.ApplyReverseMappingAsync(rig.Fixture.ExamId, new SDS.Application.LearningOutcomes.ReverseBookletMappingRequest { BookletCode = "B" }, default);

        Assert.Equal([3, 2, 1], reversed!.BookletMappings.Single().Items.Select(item => item.BookletQuestionNumber));
        Assert.Equal(3, reversed.Suggestions!.Count);
    }

    [Fact]
    public async Task M9_9_UserWithoutCourseAccessGetsNothing()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());
        var outsider = rig.As(rig.Fixture.Outsider);

        Assert.Null(await outsider.SuggestAsync(rig.Fixture.ExamId, default));
        Assert.Null(await outsider.ApproveAsync(rig.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 1, BookletQuestionNumber = 1 }] }, default));
        Assert.Null(await outsider.RejectAsync(rig.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default));
        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
        Assert.Empty(rig.Fixture.Context.BookletQuestionMappings);
    }

    [Fact]
    public async Task M9_9_ChoiceMapSuggestionWithKeyMismatchShowsWarningOnPage()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var page = await rig.Fixture.Outcomes.GetExamPageAsync(rig.Fixture.ExamId, default);

        Assert.NotEmpty(page!.Warnings!);
        Assert.All(page.Warnings!, item => Assert.Contains("cevap anahtarı ile şık eşlemesi uyuşmuyor", item));
    }

    [Fact]
    public async Task M9_9_SuggestionsOutsideTheKeyQuestionRangeAreDropped()
    {
        await using var rig = await Rig.CreateAsync();
        var reference = Reference();
        reference.Add(Q(4, "Fazladan dördüncü soru metni burada", "a1", "a2", "a3", "a4", "a5"));
        var booklet = Shuffled().ToList();
        booklet.Add(Q(4, "Fazladan dördüncü soru metni burada", "a1", "a2", "a3", "a4", "a5"));
        await rig.ApproveAsync("A", reference);

        await rig.ApproveAsync("B", booklet);

        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
        Assert.DoesNotContain(rig.Fixture.Context.BookletMappingSuggestions, item => item.ReferenceQuestionNumber > 3 || item.BookletQuestionNumber > 3);
    }

    [Fact]
    public async Task M9_9_SuggestionFailureDoesNotBreakPaperApproval()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BB")));
        var papers = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), fixture.Instructor, new QuestionPaperParser(), new AuditLog(fixture.Context, fixture.Instructor), new ThrowingGenerator());
        using var stream = new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.pdf"));
        var upload = await papers.UploadAsync(fixture.ExamId, stream, "soru-kagidi.pdf", default, "B");

        var approval = await papers.ApproveAsync(fixture.ExamId, upload!.Paper.Id, new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Text = "Soru", Answer = "A" }] }, default);

        Assert.Null(approval!.Suggestion);
        Assert.Single(fixture.Context.QuestionPaperApprovals);
    }

    private sealed class ThrowingGenerator : IBookletMappingSuggestionGenerator
    {
        public Task<IReadOnlyList<BookletSuggestionSummary>> GenerateAsync(Guid examId, string? onlyBookletCode, System.Threading.CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("öneri üretilemedi");
        }
    }

    [Fact]
    public async Task M9_12_SavingTheAnswerKeyAfterPapersWereApprovedGeneratesSuggestions()
    {
        await using var rig = await Rig.CreateAsync(withKey: false);
        await rig.AddApprovedPaperAsync(null, Reference());
        await rig.AddApprovedPaperAsync("B", Shuffled());

        await rig.KeyWithGenerator.UpdateAsync(rig.Fixture.ExamId, ScoringFixture.KeyRequest(100, 3, ("A", "ABC"), ("B", "CAB")), default);

        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
    }

    [Fact]
    public async Task M9_12_ResavingTheKeyRegeneratesDeletedSuggestions()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        await rig.KeyWithGenerator.UpdateAsync(rig.Fixture.ExamId, ScoringFixture.KeyRequest(100, 3, ("A", "ABC"), ("B", "CAB")), default);

        Assert.Equal(3, await rig.Fixture.Context.BookletMappingSuggestions.CountAsync());
    }

    [Fact]
    public async Task M9_12_OpeningTheMappingStepGeneratesSuggestionsLazilyOnlyOnce()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.AddApprovedPaperAsync(null, Reference());
        await rig.AddApprovedPaperAsync("B", Shuffled());
        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);

        var first = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);
        Assert.Equal(3, first!.Suggestions!.Count);

        await rig.Suggestions.RejectAsync(rig.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default);
        var second = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);
        Assert.Empty(second!.Suggestions!);
        Assert.Equal(1, await rig.Fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.BookletMappingSuggested));
    }

    [Fact]
    public async Task M9_12_LazyGenerationDoesNotRunWithSavedMappingsOrForOutsiders()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.AddApprovedPaperAsync(null, Reference());
        await rig.AddApprovedPaperAsync("B", Shuffled());

        Assert.Null(await rig.As(rig.Fixture.Outsider).GetPageAsync(rig.Fixture.ExamId, default));
        Assert.Empty(rig.Fixture.Context.BookletMappingSuggestions);

        await rig.Fixture.Outcomes.ApplyReverseMappingAsync(rig.Fixture.ExamId, new SDS.Application.LearningOutcomes.ReverseBookletMappingRequest { BookletCode = "B" }, default);
        var page = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);
        Assert.Empty(page!.Suggestions!);
    }

    [Fact]
    public async Task M9_12_NoteNamesBookletMissingFromTheAnswerKey()
    {
        await using var rig = await Rig.CreateAsync(withKey: false);
        await rig.Fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 3, ("A", "ABC")));
        await rig.Fixture.AddStudentAsync("500", "A", "ABC");
        await rig.Fixture.AddStudentAsync("501", "B", "CAB");
        await rig.AddApprovedPaperAsync(null, Reference());
        await rig.AddApprovedPaperAsync("B", Shuffled());

        var page = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);

        Assert.Equal("Cevap anahtarında B kitapçığı tanımlı değil.", page!.SuggestionNote);
    }

    [Fact]
    public async Task M9_12_NoteNamesBookletWhosePaperIsNotApproved()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.AddApprovedPaperAsync(null, Reference());

        var onlyReference = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);
        Assert.Equal("B kitapçığının sınav kâğıdı onaylanmamış.", onlyReference!.SuggestionNote);
    }

    [Fact]
    public async Task M9_12_NoteNamesReferenceBookletFirstWhenNothingIsApproved()
    {
        await using var rig = await Rig.CreateAsync();

        var page = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);

        Assert.Equal("A kitapçığının sınav kâğıdı onaylanmamış. B kitapçığının sınav kâğıdı onaylanmamış.", page!.SuggestionNote);
    }

    [Fact]
    public async Task M9_12_NoteIsEmptyWhenSuggestionsExist()
    {
        await using var rig = await Rig.CreateAsync();
        await rig.ApproveAsync("A", Reference());
        await rig.ApproveAsync("B", Shuffled());

        var page = await rig.Suggestions.GetPageAsync(rig.Fixture.ExamId, default);

        Assert.Null(page!.SuggestionNote);
    }

    private static ApproveBookletSuggestionItem Item(BookletMappingSuggestion suggestion)
    {
        return new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = suggestion.ReferenceQuestionNumber, BookletQuestionNumber = suggestion.BookletQuestionNumber, ChoiceMap = suggestion.ChoiceMap };
    }

    internal static List<(int Number, string Text, string[] Options)> Reference()
    {
        return
        [
            (1, "Önbellek vuruş oranı hangi değere en yakındır", ["0,95", "0,5", "1", "1,05", "2"]),
            (2, "Boru hattı hazard türlerinden biri hangisidir", ["Yapısal", "Mantıksal", "Fiziksel", "Zamansal", "Dinamik"]),
            (3, "Von Neumann mimarisinde program nerede saklanır", ["Bellek", "Disk", "Yazmaç", "Önbellek", "Ağ"])
        ];
    }

    internal static List<(int Number, string Text, string[] Options)> Shuffled()
    {
        return
        [
            Q(1, "von neumann mimarisinde program nerede saklanır?", "Ağ", "Önbellek", "Bellek", "Yazmaç", "Disk"),
            Q(2, "Önbellek vuruş oranı hangi değere en yakındır", "2", "1,05", "0,95", "1", "0,5"),
            Q(3, "Boru hattı hazard türlerinden biri hangisidir", "Fiziksel", "Yapısal", "Dinamik", "Mantıksal", "Zamansal")
        ];
    }

    private static (int Number, string Text, string[] Options) Q(int number, string text, params string[] options) => (number, text, options);

    internal sealed class Rig : IAsyncDisposable
    {
        private Rig(ScoringFixture fixture)
        {
            Fixture = fixture;
            Ai = new FakeAiClient();
            Suggestions = Build(fixture.Instructor);
            Papers = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor), fixture.Instructor, new QuestionPaperParser(), new AuditLog(fixture.Context, fixture.Instructor), Suggestions);
        }

        public ScoringFixture Fixture { get; }
        public FakeAiClient Ai { get; }
        public BookletMappingSuggestionService Suggestions { get; }
        public QuestionPaperService Papers { get; }

        public static async Task<Rig> CreateAsync(bool withKey = true)
        {
            var fixture = await ScoringFixture.CreateAsync();
            if (withKey) await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 3, ("A", "ABC"), ("B", "CAB")));
            return new Rig(fixture);
        }

        public AnswerKeyService KeyWithGenerator => new(Fixture.Context, new AccessPolicy(Fixture.Context, Fixture.Instructor), new AuditLog(Fixture.Context, Fixture.Instructor), Fixture.Instructor, Suggestions);

        public async Task AddApprovedPaperAsync(string? code, IEnumerable<(int Number, string Text, string[] Options)> questions)
        {
            var version = new QuestionPaperVersion { Id = Guid.NewGuid(), ExamId = Fixture.ExamId, VersionNo = await Fixture.Context.QuestionPaperVersions.CountAsync() + 1, BookletCode = code, FileName = "k.pdf", Format = QuestionPaperFormat.Pdf, SizeBytes = 1, Content = [1], IsParseable = true, UploadedAt = DateTime.UtcNow };
            var approved = questions.Select(item => new ApprovedQuestion(item.Number, item.Text, item.Options.Select((text, index) => new ParsedPaperOption(((char)('A' + index)).ToString(), text)).ToList(), "A", null)).ToList();
            var json = System.Text.Json.JsonSerializer.Serialize(approved, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Fixture.Context.QuestionPaperVersions.Add(version);
            Fixture.Context.QuestionPaperApprovals.Add(new QuestionPaperApproval { Id = Guid.NewGuid(), QuestionPaperVersionId = version.Id, QuestionsJson = json, ApprovedAt = DateTime.UtcNow });
            await Fixture.Context.SaveChangesAsync();
        }

        public BookletMappingSuggestionService As(ICurrentUser user) => Build(user);

        public async Task<QuestionPaperApprovalResponse> ApproveAsync(string code, IEnumerable<(int Number, string Text, string[] Options)> questions)
        {
            using var stream = new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.pdf"));
            var upload = await Papers.UploadAsync(Fixture.ExamId, stream, "soru-kagidi.pdf", default, code);
            var request = new ApproveQuestionPaperRequest
            {
                Questions = questions.Select(item => new ApprovedQuestionInput
                {
                    Number = item.Number,
                    Text = item.Text,
                    Answer = "A",
                    Options = item.Options.Select((text, index) => new ApprovedOptionInput { Label = ((char)('A' + index)).ToString(), Text = text }).ToList()
                }).ToList()
            };
            return (await Papers.ApproveAsync(Fixture.ExamId, upload!.Paper.Id, request, default))!;
        }

        public ValueTask DisposeAsync() => Fixture.DisposeAsync();

        private BookletMappingSuggestionService Build(ICurrentUser user)
        {
            var access = new AccessPolicy(Fixture.Context, user);
            var audit = new AuditLog(Fixture.Context, user);
            return new BookletMappingSuggestionService(Fixture.Context, access, Ai, new LearningOutcomeService(Fixture.Context, access, audit), audit);
        }
    }
}
