// Sınav değerlendirme ve iyileştirme önerileri: yapay zekâ taslağı, doğrulama, gizlilik, onay ve rapor davranışlarını FakeAiClient ile doğrular.
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AiSuggestions;
using SDS.Application.Analysis;
using SDS.Application.ExamCommentary;
using SDS.Application.LearningOutcomes;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

public sealed class ExamCommentaryTests
{
    private const string HeavyHeading = "Değerlendirme ve İyileştirme Önerileri";

    private sealed record Setup(ScoringFixture Fixture, FakeAiClient Client, string[] Codes, AnalysisResponse Analysis);

    private static ExamCommentaryService Service(ScoringFixture fixture, FakeAiClient client, ICommentaryDraftStore? store = null, ICurrentUser? user = null)
    {
        var actor = user ?? fixture.Instructor;
        var access = new AccessPolicy(fixture.Context, actor);
        return new ExamCommentaryService(fixture.Context, access, actor, client, new AnalysisService(fixture.Context, access), store ?? new CommentaryDraftStore(), new AuditLog(fixture.Context, actor));
    }

    private static async Task<Setup> PrepareAsync(bool complete = true)
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        var answers = new[] { "AAAA", "CAAB", "CABB", "CBBB", "CCBB", "ACBB" };
        for (var index = 0; index < answers.Length; index++) await fixture.AddStudentAsync($"2023100{index + 1}", "A", answers[index]);
        await fixture.CalculateAsync();
        var descriptions = new[] { "Temel kavramları açıklar", "Problemleri çözer" };
        foreach (var description in descriptions) await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = description }, default);
        var current = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.ToDictionary(item => item.Description);
        var codes = descriptions.Select(item => current[item].Code).ToArray();
        AnalysisResponse analysis = null!;
        if (complete)
        {
            var request = new CompleteExamRequest
            {
                LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest
                {
                    Mappings =
                    [
                        new LearningOutcomeQuestionMapInput { LearningOutcomeId = current[descriptions[0]].Id, QuestionNumbers = [1, 2] },
                        new LearningOutcomeQuestionMapInput { LearningOutcomeId = current[descriptions[1]].Id, QuestionNumbers = [3, 4] }
                    ]
                }
            };
            await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);
            analysis = (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;
        }
        return new Setup(fixture, new FakeAiClient(), codes, analysis);
    }

    private static string Json(string summary, params object[] suggestions)
    {
        return JsonSerializer.Serialize(new { summary, suggestions });
    }

    private static object Item(int[] questions, string[] codes, decimal? rate, string text = "Soru ifadesi gözden geçirilmeli.")
    {
        return new { questionNumbers = questions, outcomeCodes = codes, rate, text };
    }

    [Fact]
    public async Task B4_DraftIsBuiltFromAggregatesAndNothingIsSaved()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var question = setup.Analysis.Questions.First(item => item.QuestionNumber == 1);
        setup.Client.Respond = _ => Json("Genel olarak sınav orta güçlükte geçti.", Item([1], [setup.Codes[0]], question.SuccessRate));

        var draft = (await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default))!;

        Assert.Equal("sahte-model", draft.Model);
        Assert.Contains("Genel olarak sınav orta güçlükte geçti.", draft.Text);
        Assert.Contains("İyileştirme Önerileri:", draft.Text);
        Assert.Contains($"[S1 · {setup.Codes[0]} · %", draft.Text);
        Assert.Single(draft.Suggestions);
        Assert.Empty(await fixture.Context.ExamCommentaries.ToListAsync());
        var audit = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AiCommentaryGenerated);
        Assert.Contains("Model=sahte-model", audit.NewValue);
        Assert.DoesNotContain("orta güçlükte", audit.NewValue);
        Assert.DoesNotContain("Soru ifadesi", audit.NewValue);
    }

    [Fact]
    public async Task B4_SuggestionsWithUnknownQuestionOrOutcomeCodeAreDropped()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(
            "Özet.",
            Item([99], [setup.Codes[0]], null, "Var olmayan soru."),
            Item([1], ["D.Ö.Ç.77"], null, "Var olmayan çıktı."),
            Item([1, 98], [], null, "Karışık geçersiz."),
            Item([], [], null, "Dayanaksız."),
            Item([2], [setup.Codes[0].ToLowerInvariant()], null, "Geçerli öneri."));

        var draft = (await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default))!;

        var kept = Assert.Single(draft.Suggestions);
        Assert.Equal("Geçerli öneri.", kept.Text);
        Assert.Equal([setup.Codes[0]], kept.OutcomeCodes);
        Assert.DoesNotContain("Var olmayan", draft.Text);
    }

    [Fact]
    public async Task B4_FabricatedRateIsCorrectedAndRealRatesAreKept()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var question = setup.Analysis.Questions.First(item => item.QuestionNumber == 1);
        var wrongOption = setup.Analysis.Choices.Where(item => item.QuestionNumber == 1).SelectMany(item => item.Choices).Where(item => !item.IsCorrect).OrderByDescending(item => item.Percentage).First();
        setup.Client.Respond = _ => Json(
            "Özet.",
            Item([1], [], 99.9m, "Uydurma oran."),
            Item([1], [], wrongOption.Percentage + 0.5m, "Çeldirici oranı."),
            Item([1, 2], [], 12.3m, "Çoklu soru uydurma."),
            Item([], [setup.Codes[1]], 5m, "Tek ÖÇ uydurma."));

        var draft = (await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default))!;

        Assert.Equal(4, draft.Suggestions.Count);
        Assert.Equal(question.SuccessRate, draft.Suggestions[0].Rate);
        Assert.Equal(wrongOption.Percentage + 0.5m, draft.Suggestions[1].Rate);
        Assert.Null(draft.Suggestions[2].Rate);
        var outcome = setup.Analysis.LearningOutcomes.Single(item => item.Code == setup.Codes[1]);
        Assert.Equal(outcome.RoundedSuccessRate ?? outcome.SuccessRate, draft.Suggestions[3].Rate);
    }

    [Fact]
    public async Task B4_AtMostFiveSuggestionsAreKept()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Özet.", Enumerable.Range(1, 4).Concat(Enumerable.Range(1, 4)).Select(number => Item([number], [], null, $"Öneri {number}")).Cast<object>().ToArray());

        var draft = (await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default))!;

        Assert.Equal(5, draft.Suggestions.Count);
    }

    [Fact]
    public async Task B4_RequestHasStatisticsButNoStudentOrInstructorData()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Özet.");

        await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default);

        var request = Assert.Single(setup.Client.Requests);
        var all = request.SystemInstruction + "\n" + request.Prompt;
        Assert.Contains(setup.Codes[0], request.Prompt);
        Assert.Contains("Temel kavramları açıklar", request.Prompt);
        Assert.Contains("mostChosenWrong", request.Prompt);
        Assert.Contains("discrimination", request.Prompt);
        Assert.Contains("yalnızca verilen sayıları kullan", request.SystemInstruction, StringComparison.OrdinalIgnoreCase);
        for (var index = 1; index <= 6; index++) Assert.DoesNotContain($"2023100{index}", all);
        Assert.DoesNotContain("Eğitmen", all);
        Assert.DoesNotContain("Öğrenci", all);
        Assert.Null(request.Attachment);
    }

    [Fact]
    public async Task B4_ApprovedQuestionTextsAreIncludedWhenAvailable()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var paper = new QuestionPaperVersion { Id = Guid.NewGuid(), ExamId = fixture.ExamId, VersionNo = 1, FileName = "k.pdf", Format = QuestionPaperFormat.Pdf, Content = [1], UploadedAt = DateTime.UtcNow };
        fixture.Context.QuestionPaperVersions.Add(paper);
        fixture.Context.QuestionPaperApprovals.Add(new QuestionPaperApproval
        {
            Id = Guid.NewGuid(),
            QuestionPaperVersionId = paper.Id,
            ApprovedAt = DateTime.UtcNow,
            QuestionsJson = "[{\"number\":1,\"text\":\"Yığın veri yapısı nedir?\",\"options\":[],\"answer\":\"A\",\"points\":25}]"
        });
        await fixture.Context.SaveChangesAsync();
        setup.Client.Respond = _ => Json("Özet.");

        await Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default);

        Assert.Contains("Yığın veri yapısı nedir?", setup.Client.Requests.Single().Prompt);
    }

    [Fact]
    public async Task B4_ManualCommentaryIsSavedWithoutAiAndReadBack()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.IsConfigured = false;
        var service = Service(fixture, setup.Client);

        var saved = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "  Sınav hedeflenen düzeyde geçti.\r\nİkinci satır.  " }, default))!;
        var state = (await service.GetAsync(fixture.ExamId, default))!;

        Assert.Equal(CommentarySources.Manual, saved.Source);
        Assert.Null(saved.Model);
        Assert.Equal("Sınav hedeflenen düzeyde geçti.\nİkinci satır.", saved.Text);
        Assert.Equal("Eğitmen", saved.ApprovedByName);
        Assert.Empty(setup.Client.Requests);
        Assert.False(state.AiConfigured);
        Assert.True(state.CanEdit);
        Assert.True(state.ExamCompleted);
        Assert.Equal(saved.Text, state.Saved!.Text);
        var audit = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.ExamCommentarySaved);
        Assert.Contains("Kaynak=Manual", audit.NewValue);
        Assert.DoesNotContain("hedeflenen", audit.NewValue);
    }

    [Fact]
    public async Task B4_SaveMarksUnchangedDraftAsAiAndChangedDraftAsAiEdited()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var store = new CommentaryDraftStore();
        setup.Client.Respond = _ => Json("Taslak özet.", Item([1], [], null, "Öneri."));
        var service = Service(fixture, setup.Client, store);

        var first = (await service.DraftAsync(fixture.ExamId, default))!;
        var unchanged = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = first.Text, DraftId = first.DraftId }, default))!;
        var second = (await service.DraftAsync(fixture.ExamId, default))!;
        var edited = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = second.Text + "\nEk not.", DraftId = second.DraftId }, default))!;

        Assert.Equal(CommentarySources.Ai, unchanged.Source);
        Assert.Equal("sahte-model", unchanged.Model);
        Assert.Single(unchanged.Suggestions);
        Assert.Equal(CommentarySources.AiEdited, edited.Source);
        Assert.Equal(1, await fixture.Context.ExamCommentaries.CountAsync());
    }

    [Fact]
    public async Task B4_EditingSavedAiCommentaryWithoutNewDraftKeepsAiEditedSourceAndModel()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Taslak özet.");
        var service = Service(fixture, setup.Client);
        var draft = (await service.DraftAsync(fixture.ExamId, default))!;
        var first = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = draft.Text, DraftId = draft.DraftId }, default))!;

        var same = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = draft.Text }, default))!;
        var changed = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = draft.Text + " Düzeltme." }, default))!;

        Assert.Equal(CommentarySources.Ai, first.Source);
        Assert.Equal(CommentarySources.Ai, same.Source);
        Assert.Equal(CommentarySources.AiEdited, changed.Source);
        Assert.Equal("sahte-model", changed.Model);
        Assert.Equal(first.CreatedAt, changed.CreatedAt);
    }

    [Fact]
    public async Task B4_UnknownOrForeignDraftIdIsTreatedAsEditedNotAsPlainAi()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client);

        var saved = (await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Metin.", DraftId = Guid.NewGuid() }, default))!;

        Assert.Equal(CommentarySources.AiEdited, saved.Source);
        Assert.Empty(saved.Suggestions);
    }

    [Fact]
    public async Task B4_DraftBeforeCompletionAndSaveBeforeCompletionAreConflicts()
    {
        var setup = await PrepareAsync(complete: false);
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(fixture.ExamId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Metin." }, default));

        Assert.Empty(setup.Client.Requests);
        Assert.Empty(await fixture.Context.ExamCommentaries.ToListAsync());
        Assert.False((await service.GetAsync(fixture.ExamId, default))!.ExamCompleted);
    }

    [Fact]
    public async Task B4_OutsiderCannotReadDraftOrSave()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client, user: fixture.Outsider);

        Assert.Null(await service.GetAsync(fixture.ExamId, default));
        Assert.Null(await service.DraftAsync(fixture.ExamId, default));
        Assert.Null(await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Metin." }, default));

        Assert.Empty(setup.Client.Requests);
        Assert.Empty(await fixture.Context.ExamCommentaries.ToListAsync());
    }

    [Fact]
    public async Task B4_AiOffDraftFailsWithMessageAndManualPathStillWorks()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.IsConfigured = false;
        var service = Service(fixture, setup.Client);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(fixture.ExamId, default));
        var saved = await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Elle yazılan değerlendirme." }, default);

        Assert.Equal(AiMessages.NotConfigured, failure.Message);
        Assert.Equal(CommentarySources.Manual, saved!.Source);
        Assert.Equal(AiMessages.NotConfigured, (await service.GetAsync(fixture.ExamId, default))!.AiMessage);
    }

    [Theory]
    [InlineData(AiFailure.QuotaExceeded)]
    [InlineData(AiFailure.Unavailable)]
    [InlineData(AiFailure.Timeout)]
    public async Task B4_AiFailureSurfacesItsMessageAndWritesNoAuditOrDraft(AiFailure failure)
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Failure = new AiClientException(failure, "Hata iletisi.");

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).DraftAsync(fixture.ExamId, default));

        Assert.Equal("Hata iletisi.", thrown.Message);
        Assert.DoesNotContain(await fixture.Context.AuditEntries.ToListAsync(), item => item.Action == AuditActions.AiCommentaryGenerated);
    }

    [Fact]
    public async Task B4_MalformedOrSummarylessAiResponseIsRejected()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var service = Service(fixture, setup.Client);

        setup.Client.Respond = _ => "bu json değil";
        var broken = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(fixture.ExamId, default));
        setup.Client.Respond = _ => Json("  ");
        var empty = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DraftAsync(fixture.ExamId, default));

        Assert.Equal(AiMessages.InvalidResponse, broken.Message);
        Assert.Equal(AiMessages.InvalidResponse, empty.Message);
    }

    [Fact]
    public async Task B4_EmptyTextIsRejected()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;

        await Assert.ThrowsAsync<ArgumentException>(() => Service(fixture, setup.Client).SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "  \r\n " }, default));
    }

    [Fact]
    public async Task B4_UnapprovedDraftIsNotInTheReportAndApprovedTextIs()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Taslak özet metni.");
        var service = Service(fixture, setup.Client);
        var draft = (await service.DraftAsync(fixture.ExamId, default))!;

        var before = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default);
        Assert.DoesNotContain(SheetNames(before!.Content), name => name.StartsWith("Değerlendirme Önerileri", StringComparison.Ordinal));
        Assert.DoesNotContain("Taslak özet metni.", SheetText(before.Content));

        await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = draft.Text, DraftId = draft.DraftId }, default);
        var after = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default);

        Assert.Contains("Değerlendirme Önerileri", SheetNames(after!.Content));
        Assert.Contains("Taslak özet metni.", SheetText(after.Content));
        Assert.Contains("Yapay zekâ (model: sahte-model) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır.", SheetText(after.Content));
    }

    [Fact]
    public async Task B4_ManualCommentaryInReportHasNoAiNote()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        await Service(fixture, setup.Client).SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Elle yazıldı." }, default);

        var file = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Xlsx, default);

        Assert.Contains("Elle yazıldı.", SheetText(file!.Content));
        Assert.DoesNotContain("yapay zekâ (model", SheetText(file.Content));
    }

    [Fact]
    public async Task B4_PdfHasSectionOnlyWhenApprovedTextExists()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;

        var without = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default);
        await Service(fixture, setup.Client).SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = "Onaylı değerlendirme." }, default);
        var with = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default);

        Assert.DoesNotContain(HeavyHeading, PdfText(without!.Content));
        var text = PdfText(with!.Content);
        Assert.Contains(HeavyHeading, text);
        Assert.Contains("Onaylı değerlendirme.", text);
        Assert.True(text.IndexOf(HeavyHeading, StringComparison.Ordinal) > text.IndexOf("Öğrenme Çıktıları", StringComparison.Ordinal));
    }

    [Fact]
    public void B4_SectionIsAbsentWithoutTextAndAiNoteOnlyForAiSources()
    {
        Assert.Null(ExamCommentarySection.Build(null));
        Assert.Null(ExamCommentarySection.Build(new CommentaryReport("   ", true, "m")));

        var ai = ExamCommentarySection.Build(new CommentaryReport("Birinci.\nİkinci.", true, "gemini-2.5-flash"))!;
        var manual = ExamCommentarySection.Build(new CommentaryReport("Birinci.", false, null))!;

        Assert.Equal(HeavyHeading, ai.Name);
        var rows = ai.Tables.Single().Rows.Select(row => row[0].Text).ToList();
        Assert.Equal(["Birinci.", "İkinci.", "Yapay zekâ (model: gemini-2.5-flash) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır."], rows);
        Assert.Equal(["Birinci."], manual.Tables.Single().Rows.Select(row => row[0].Text));
    }

    [Fact]
    public void B4_SuggestionLinesAreRenderedAsBulletsInReportSection()
    {
        var section = ExamCommentarySection.Build(new CommentaryReport("Özet.\n\nİyileştirme Önerileri:\n• [S1] Birinci.\n- İkinci.\n* Üçüncü.", false, null))!;

        var rows = section.Tables.Single().Rows.Select(row => row[0].Text).ToList();

        Assert.Equal(["Özet.", "İyileştirme Önerileri:", "• [S1] Birinci.", "• İkinci.", "• Üçüncü."], rows);
    }

    [Fact]
    public async Task B4_ApprovedAiDraftSuggestionsAreBulletedInPdfWithAiNote()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json("Genel özet.", Item([1], [], null, "Soru ifadesi gözden geçirilmeli."));
        var service = Service(fixture, setup.Client);
        var draft = (await service.DraftAsync(fixture.ExamId, default))!;
        await service.SaveAsync(fixture.ExamId, new SaveCommentaryRequest { Text = draft.Text, DraftId = draft.DraftId }, default);

        var pdf = await fixture.Analysis.ExportAsync(fixture.ExamId, ReportFormat.Pdf, default);

        var text = PdfText(pdf!.Content);
        Assert.Contains("• [S1", text);
        Assert.Contains("Yapay zekâ (model: sahte-model) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır.", text);
    }

    private static string[] SheetNames(byte[] content)
    {
        using var workbook = new XLWorkbook(new MemoryStream(content));
        return workbook.Worksheets.Select(item => item.Name).ToArray();
    }

    private static string SheetText(byte[] content)
    {
        using var workbook = new XLWorkbook(new MemoryStream(content));
        return string.Join("\n", workbook.Worksheets.SelectMany(sheet => sheet.CellsUsed()).Select(cell => cell.GetFormattedString()));
    }

    private static string PdfText(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join("\n", document.GetPages().Select(page => page.Text));
    }
}
