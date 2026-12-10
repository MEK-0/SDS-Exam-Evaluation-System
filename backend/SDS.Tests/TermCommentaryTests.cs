// Dönem değerlendirme ve iyileştirme önerileri: yapay zekâ taslağı, doğrulama, gizlilik, dondurulmuş dönem, onay ve rapor davranışlarını FakeAiClient ile doğrular.
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AiSuggestions;
using SDS.Application.ExamCommentary;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;
using static SDS.Tests.ArchiveFixture;

namespace SDS.Tests;

public sealed class TermCommentaryTests
{
    private const string Heading = "Dönem Değerlendirmesi ve İyileştirme Önerileri";

    private sealed record Setup(ScoringFixture Fixture, FakeAiClient Client, Offering Current, Offering Previous, string[] Codes, LearningOutcomeSetVersion Version);

    private static TermCommentaryService Service(ScoringFixture fixture, FakeAiClient client, ICommentaryDraftStore? store = null, ICurrentUser? user = null)
    {
        var actor = user ?? fixture.Instructor;
        var access = new AccessPolicy(fixture.Context, actor);
        return new TermCommentaryService(
            fixture.Context,
            access,
            actor,
            client,
            new TermAnalysisService(fixture.Context, access),
            new TermComparisonService(fixture.Context, access),
            store ?? new CommentaryDraftStore(),
            new AuditLog(fixture.Context, actor));
    }

    private static async Task<Setup> PrepareAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var current = await AddOfferingAsync(fixture, "2025-2026", ["AAAA", "BBBB", "AABB", "BBBB"], version, ExamType.Midterm, ExamType.Final);
        var previous = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "AAAA"], version, ExamType.Midterm, ExamType.Final);
        var codes = version.Outcomes.OrderBy(item => item.DisplayOrder).Select(item => item.Code).ToArray();
        return new Setup(fixture, new FakeAiClient(), current, previous, codes, version);
    }

    private static string Json(string summary, string[] strengths, string[] weaknesses, params object[] suggestions)
    {
        return JsonSerializer.Serialize(new { summary, strengths, weaknesses, suggestions });
    }

    private static object Item(string[] codes, decimal? rate, string text = "Konu tekrarı planlanmalı.")
    {
        return new { outcomeCodes = codes, rate, text };
    }

    private static async Task<TermComparisonRow> CurrentRowAsync(Setup setup)
    {
        var access = new AccessPolicy(setup.Fixture.Context, setup.Fixture.Instructor);
        var comparison = (await new TermComparisonService(setup.Fixture.Context, access).GetAsync(await CatalogCourseIdAsync(setup.Fixture), default))!;
        return comparison.Terms.Single(item => item.CourseId == setup.Current.CourseId);
    }

    [Fact]
    public async Task D6_DraftIsBuiltFromTermAggregatesAndNothingIsSaved()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Dönem genel olarak başarılı geçti.", ["Birinci çıktı güçlü."], ["İkinci çıktı zayıf."], Item([setup.Codes[1]], null));

        var draft = (await Service(fixture, setup.Client).DraftAsync(setup.Current.CourseId, default))!;

        Assert.Equal("sahte-model", draft.Model);
        Assert.Contains("Dönem genel olarak başarılı geçti.", draft.Text);
        Assert.Contains("Güçlü Yönler:\n• Birinci çıktı güçlü.", draft.Text);
        Assert.Contains("Zayıf Yönler:\n• İkinci çıktı zayıf.", draft.Text);
        Assert.Contains($"İyileştirme Önerileri:\n• [{setup.Codes[1]}", draft.Text);
        Assert.Single(draft.Suggestions);
        Assert.Empty(await fixture.Context.TermCommentaries.ToListAsync());
        var audit = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AiTermCommentaryGenerated);
        Assert.Contains("Model=sahte-model", audit.NewValue);
        Assert.DoesNotContain("genel olarak", audit.NewValue);
        Assert.DoesNotContain("Konu tekrarı", audit.NewValue);
    }

    [Fact]
    public async Task D6_RequestHasTermStatisticsAndPreviousTermButNoStudentOrInstructorData()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Özet.", [], []);

        await Service(fixture, setup.Client).DraftAsync(setup.Current.CourseId, default);

        var request = Assert.Single(setup.Client.Requests);
        var all = request.SystemInstruction + "\n" + request.Prompt;
        Assert.Contains(setup.Codes[0], request.Prompt);
        Assert.Contains("Birinci çıktı", request.Prompt);
        Assert.Contains("weightedAverage", request.Prompt);
        Assert.Contains("components", request.Prompt);
        Assert.Contains("letters", request.Prompt);
        Assert.Contains("previous", request.Prompt);
        Assert.Contains("2023-2024", request.Prompt);
        Assert.Contains("yalnızca verilen sayıları kullan", request.SystemInstruction, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Gizliad", all);
        Assert.DoesNotContain("Gizlisoyad", all);
        Assert.DoesNotContain("200000001", all);
        Assert.DoesNotContain("Eğitmen", all);
        Assert.Null(request.Attachment);
    }

    [Fact]
    public async Task D6_SuggestionsWithUnknownOutcomeCodeAreDroppedAndCaseIsNormalized()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(
            "Özet.",
            [],
            [],
            Item(["D.Ö.Ç.77"], null, "Var olmayan çıktı."),
            Item([setup.Codes[0], "YOK"], null, "Karışık geçersiz."),
            Item([setup.Codes[0].ToLowerInvariant()], null, "Geçerli öneri."),
            Item([], null, "Genel öneri."));

        var draft = (await Service(fixture, setup.Client).DraftAsync(setup.Current.CourseId, default))!;

        Assert.Equal(2, draft.Suggestions.Count);
        Assert.Equal([setup.Codes[0]], draft.Suggestions[0].OutcomeCodes);
        Assert.Equal("Genel öneri.", draft.Suggestions[1].Text);
        Assert.DoesNotContain("Var olmayan", draft.Text);
        Assert.DoesNotContain("Karışık", draft.Text);
    }

    [Fact]
    public async Task D6_FabricatedRateIsCorrectedAndRealRatesAreKept()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var row = await CurrentRowAsync(setup);
        var first = setup.Version.Outcomes.Single(item => item.Code == setup.Codes[0]);
        var real = row.Outcomes.Single(item => item.OutcomeId == first.Id).SuccessRate!.Value;
        setup.Client.Respond = _ => Json(
            "Özet.",
            [],
            [],
            Item([setup.Codes[0]], 73.3m, "Uydurma oran."),
            Item([setup.Codes[0]], real + 0.5m, "Gerçeğe yakın oran."),
            Item([setup.Codes[0], setup.Codes[1]], 3.21m, "Çoklu uydurma."),
            Item([], 7.77m, "Genel uydurma."),
            Item([], row.PassRate, "Genel gerçek oran."));

        var draft = (await Service(fixture, setup.Client).DraftAsync(setup.Current.CourseId, default))!;

        Assert.Equal(5, draft.Suggestions.Count);
        Assert.Equal(real, draft.Suggestions[0].Rate);
        Assert.Equal(real + 0.5m, draft.Suggestions[1].Rate);
        Assert.Null(draft.Suggestions[2].Rate);
        Assert.Null(draft.Suggestions[3].Rate);
        Assert.Equal(row.PassRate, draft.Suggestions[4].Rate);
    }

    [Fact]
    public async Task D6_ManualCommentaryIsSavedWithoutAiAndReadBack()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.IsConfigured = false;
        var service = Service(fixture, setup.Client);

        var saved = (await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "  Dönem hedeflenen düzeyde geçti.\r\nİkinci satır. " }, default))!;
        var state = (await service.GetAsync(setup.Current.CourseId, default))!;

        Assert.Equal(CommentarySources.Manual, saved.Source);
        Assert.Null(saved.Model);
        Assert.Equal("Dönem hedeflenen düzeyde geçti.\nİkinci satır.", saved.Text);
        Assert.Equal("Eğitmen", saved.ApprovedByName);
        Assert.Empty(setup.Client.Requests);
        Assert.False(state.AiConfigured);
        Assert.True(state.CanEdit);
        Assert.False(state.IsFrozen);
        Assert.Equal(saved.Text, state.Saved!.Text);
        var audit = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.TermCommentarySaved);
        Assert.Contains("Kaynak=Manual", audit.NewValue);
        Assert.DoesNotContain("hedeflenen", audit.NewValue);
    }

    [Fact]
    public async Task D6_SaveMarksUnchangedDraftAsAiAndChangedDraftAsAiEditedWithOneRecordPerCourse()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Taslak özet.", [], [], Item([setup.Codes[0]], null, "Öneri."));
        var service = Service(fixture, setup.Client);

        var first = (await service.DraftAsync(setup.Current.CourseId, default))!;
        var unchanged = (await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = first.Text, DraftId = first.DraftId }, default))!;
        var second = (await service.DraftAsync(setup.Current.CourseId, default))!;
        var edited = (await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = second.Text + "\nEk not.", DraftId = second.DraftId }, default))!;

        Assert.Equal(CommentarySources.Ai, unchanged.Source);
        Assert.Equal("sahte-model", unchanged.Model);
        Assert.Single(unchanged.Suggestions);
        Assert.Equal(CommentarySources.AiEdited, edited.Source);
        Assert.Equal(1, await fixture.Context.TermCommentaries.CountAsync());
    }

    [Theory]
    [InlineData(TermStatus.Closed, "apalı")]
    [InlineData(TermStatus.Archived, "rşiv")]
    public async Task D6_FrozenTermRejectsDraftAndSaveButStillReads(TermStatus status, string messagePart)
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client);
        await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "Önceden onaylanmış metin." }, default);
        var term = await fixture.Context.Terms.SingleAsync(item => item.Id == setup.Current.TermId);
        term.Status = status;
        await fixture.Context.SaveChangesAsync();

        var draft = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(setup.Current.CourseId, default));
        var save = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "Yeni metin." }, default));
        var state = (await service.GetAsync(setup.Current.CourseId, default))!;

        Assert.Contains(messagePart, draft.Message);
        Assert.Contains(messagePart, save.Message);
        Assert.True(state.IsFrozen);
        Assert.Equal("Önceden onaylanmış metin.", state.Saved!.Text);
        Assert.Empty(setup.Client.Requests);
    }

    [Fact]
    public async Task D6_OutsiderCannotReadDraftOrSave()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client, user: fixture.Outsider);

        Assert.Null(await service.GetAsync(setup.Current.CourseId, default));
        Assert.Null(await service.DraftAsync(setup.Current.CourseId, default));
        Assert.Null(await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "Metin." }, default));

        Assert.Empty(setup.Client.Requests);
        Assert.Empty(await fixture.Context.TermCommentaries.ToListAsync());
    }

    [Fact]
    public async Task D6_AiOffDraftFailsWithMessageAndManualPathStillWorks()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.IsConfigured = false;
        var service = Service(fixture, setup.Client);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(setup.Current.CourseId, default));
        var saved = await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "Elle yazılan değerlendirme." }, default);

        Assert.Equal(AiMessages.NotConfigured, failure.Message);
        Assert.Equal(CommentarySources.Manual, saved!.Source);
        Assert.Equal(AiMessages.NotConfigured, (await service.GetAsync(setup.Current.CourseId, default))!.AiMessage);
    }

    [Theory]
    [InlineData(AiFailure.QuotaExceeded)]
    [InlineData(AiFailure.Unavailable)]
    public async Task D6_AiFailureSurfacesItsMessageAndWritesNoAudit(AiFailure failure)
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Failure = new AiClientException(failure, "Hata iletisi.");

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).DraftAsync(setup.Current.CourseId, default));

        Assert.Equal("Hata iletisi.", thrown.Message);
        Assert.DoesNotContain(await fixture.Context.AuditEntries.ToListAsync(), item => item.Action == AuditActions.AiTermCommentaryGenerated);
    }

    [Fact]
    public async Task D6_MalformedOrSummarylessAiResponseIsRejected()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client);

        setup.Client.Respond = _ => "json değil";
        var broken = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(setup.Current.CourseId, default));
        setup.Client.Respond = _ => Json(" ", [], []);
        var empty = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(setup.Current.CourseId, default));

        Assert.Equal(AiMessages.InvalidResponse, broken.Message);
        Assert.Equal(AiMessages.InvalidResponse, empty.Message);
    }

    [Fact]
    public async Task D6_TermWithoutCompletedExamsCannotBeDraftedAndAiIsNotCalled()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).DraftAsync(fixture.CourseId, default));

        Assert.Empty(setup.Client.Requests);
    }

    [Fact]
    public async Task D6_EmptyTextIsRejected()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;

        await Assert.ThrowsAsync<ArgumentException>(() => Service(fixture, setup.Client).SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = " \r\n " }, default));
    }

    [Fact]
    public async Task D6_UnapprovedDraftIsNotInTheTermPdfAndApprovedTextIs()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Taslak dönem özeti.", ["Güçlü yön."], [], Item([setup.Codes[0]], null, "Öneri metni."));
        var service = Service(fixture, setup.Client);
        var report = new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));
        var draft = (await service.DraftAsync(setup.Current.CourseId, default))!;

        var before = await report.ExportAsync(setup.Current.CourseId, ReportFormat.Pdf, default);
        Assert.DoesNotContain(Heading, PdfText(before!.Content));
        Assert.DoesNotContain("Taslak dönem özeti.", PdfText(before.Content));

        await service.SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = draft.Text, DraftId = draft.DraftId }, default);
        var after = await report.ExportAsync(setup.Current.CourseId, ReportFormat.Pdf, default);

        var text = PdfText(after!.Content);
        Assert.Contains(Heading, text);
        Assert.Contains("Taslak dönem özeti.", text);
        Assert.Contains("• Güçlü yön.", text);
        Assert.Contains($"• [{setup.Codes[0]}", text);
        Assert.Contains("Yapay zekâ (model: sahte-model) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır.", text);
    }

    [Fact]
    public async Task D6_ManualTermCommentaryAppearsInWordWithoutAiNote()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        await Service(fixture, setup.Client).SaveAsync(setup.Current.CourseId, new SaveCommentaryRequest { Text = "Elle yazılan dönem değerlendirmesi." }, default);
        var report = new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor));

        var word = await report.ExportAsync(setup.Current.CourseId, ReportFormat.Docx, default);

        var xml = WordText(word!.Content);
        Assert.Contains(Heading, xml);
        Assert.Contains("Elle yazılan dönem değerlendirmesi.", xml);
        Assert.DoesNotContain("taslağı üzerinden", xml);
    }

    [Fact]
    public void D6_SectionIsAbsentWithoutTextAndHasHeadingAndNoteForAi()
    {
        Assert.Null(TermCommentarySection.Build(null));
        Assert.Null(TermCommentarySection.Build(new CommentaryReport(" ", true, "m")));

        var section = TermCommentarySection.Build(new CommentaryReport("Özet.\n• Madde.", true, "gemini-2.5-flash"))!;

        Assert.Equal(Heading, section.Name);
        Assert.Equal(["Özet.", "• Madde.", "Yapay zekâ (model: gemini-2.5-flash) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır."], section.Tables.Single().Rows.Select(row => row[0].Text));
    }

    private static string PdfText(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join("\n", document.GetPages().Select(page => page.Text));
    }

    private static string WordText(byte[] content)
    {
        using var stream = new System.IO.MemoryStream(content);
        using var package = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(stream, false);
        return package.MainDocumentPart!.Document.InnerText;
    }
}
