// K34: yapay zekâ ile sınav kâğıdı ayrıştırmasını (PDF/Word girdisi, uydurma yasağı, doğrulama, onay kaynağı, kapalı/hatalı durum, gizlilik ve yetki) FakeAiClient ile doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AiSuggestions;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using UglyToad.PdfPig.Writer;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using DrawingWordprocessing = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace SDS.Tests;

public sealed class QuestionPaperAiTests
{
    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static string Json(params object[] questions) => JsonSerializer.Serialize(new { questions });

    private static object Question(int number, string? answer = "A", decimal? points = 50, string label = "A", string? text = "Soru metni", int? page = 1, object[]? unreadable = null, string? source = "marked_on_paper", string? evidence = "Cevap: A", string? pointsEvidence = "(10 puan)", int? evidencePage = 1)
    {
        return new
        {
            answerSource = answer is null ? "none" : source,
            answerEvidence = answer is null ? null : evidence,
            answerEvidencePage = evidencePage,
            pointsEvidence = points is null ? null : pointsEvidence,
            number,
            text,
            options = new object[] { new { label, text = "Birinci" }, new { label = "B", text = "İkinci" } },
            answer,
            points,
            page,
            unreadable = unreadable ?? []
        };
    }

    private sealed record Setup(ScoringFixture Fixture, FakeAiClient Ai, QuestionPaperService Papers, QuestionPaperAiService AiService, QuestionPaperPreviewResponse Upload) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Fixture.DisposeAsync();
    }

    private static async Task<Setup> CreateAsync(string fileName = "soru-kagidi.pdf", byte[]? content = null, ICurrentUser? user = null)
    {
        var fixture = await ScoringFixture.CreateAsync();
        user ??= fixture.Instructor;
        var ai = new FakeAiClient { Respond = _ => Json(Question(1), Question(2)) };
        var papers = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));
        var aiService = new QuestionPaperAiService(fixture.Context, new AccessPolicy(fixture.Context, user), user, ai, new AiQuestionPaperParser(ai), new AuditLog(fixture.Context, user));
        using var stream = new MemoryStream(content ?? QuestionPaperFixtures.Read(fileName));
        var upload = (await papers.UploadAsync(fixture.ExamId, stream, fileName, default))!;
        return new Setup(fixture, ai, papers, aiService, upload);
    }

    private static ApproveQuestionPaperRequest Approve(IReadOnlyList<ParsedPaperQuestion> questions, Action<ApprovedQuestionInput>? edit = null)
    {
        var inputs = questions.Select(item => new ApprovedQuestionInput
        {
            Number = item.Number,
            Text = item.Text,
            Answer = item.Answer,
            Points = item.Points,
            Options = item.Options.Select(option => new ApprovedOptionInput { Label = option.Label, Text = option.Text }).ToList()
        }).ToList();
        if (edit is not null) edit(inputs[0]);
        return new ApproveQuestionPaperRequest { Questions = inputs };
    }

    private static byte[] WordWithImages(int imageCount)
    {
        using var buffer = new MemoryStream();
        using (var document = WordprocessingDocument.Create(buffer, DocumentFormat.OpenXml.WordprocessingDocumentType.Document, true))
        {
            var main = document.AddMainDocumentPart();
            var body = new Body();
            body.Append(new Paragraph(new Run(new Text("1. Aşağıdaki şekle göre sonucu bulunuz."))));
            for (var index = 0; index < imageCount; index++)
            {
                var part = main.AddImagePart(ImagePartType.Png);
                using (var image = new MemoryStream(TinyPng)) part.FeedData(image);
                var id = main.GetIdOfPart(part);
                var blip = new A.Blip { Embed = id };
                var drawing = new DrawingWordprocessing.Inline(new A.Graphic(new A.GraphicData(blip)));
                body.Append(new Paragraph(new Run(new Text($"Şekil {index + 1}")), new Run(new DocumentFormat.OpenXml.Wordprocessing.Drawing(drawing))));
            }

            main.Document = new Document(body);
            main.Document.Save();
        }

        return buffer.ToArray();
    }

    private static async Task<ParsedPaperQuestion> ParseOneAsync(Setup setup, object question)
    {
        setup.Ai.Respond = _ => Json(question);
        var response = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;
        return response.Result.Questions.Single();
    }

    private static byte[] ScannedPdf()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        return builder.Build();
    }

    [Fact]
    public async Task Y_Evidence_SourceNoneDropsAnswerEvenWhenModelGaveOne()
    {
        await using var setup = await CreateAsync();

        var question = await ParseOneAsync(setup, Question(1, answer: "E", source: "none"));

        Assert.Null(question.Answer);
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason == "Kâğıtta işaretli doğru cevap bulunamadı.");
    }

    [Fact]
    public async Task Y_Evidence_EmptyEvidenceDropsAnswer()
    {
        await using var setup = await CreateAsync();

        var question = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "  "));

        Assert.Null(question.Answer);
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason == "Kâğıtta işaretli doğru cevap bulunamadı.");
    }

    [Fact]
    public async Task Y_Evidence_WithoutAnswerLetterDropsAnswer()
    {
        await using var setup = await CreateAsync();

        var question = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "Cevap: A"));

        Assert.Null(question.Answer);
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason == "Cevap kanıtı doğrulanamadı.");
    }

    [Theory]
    [InlineData("(a)")]
    [InlineData("a)")]
    [InlineData("A")]
    [InlineData("Cevap: A")]
    [InlineData("1 | A")]
    [InlineData("1-A")]
    public async Task Y_Evidence_AcceptedFormsAreRecognisedOnScannedPdf(string evidence)
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());

        var question = await ParseOneAsync(setup, Question(1, answer: "A", source: "answer_table", evidence: evidence));

        Assert.Equal("A", question.Answer);
        Assert.Equal("answer_table", question.AnswerSource);
        Assert.Equal(evidence, question.AnswerEvidence);
    }

    [Fact]
    public async Task Y_Evidence_LetterInsideWordIsNotEvidence()
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());

        var question = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "Cevap anahtarı"));

        Assert.Null(question.Answer);
    }

    [Fact]
    public async Task Y_Evidence_DocxEvidenceMissingFromExtractedTextDropsAnswer()
    {
        await using var setup = await CreateAsync("soru-kagidi.docx");

        var question = await ParseOneAsync(setup, Question(1, answer: "B", evidence: "Kesin Cevap: B", page: null, evidencePage: null));

        Assert.Null(question.Answer);
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason == "Kanıt kâğıtta bulunamadı.");
    }

    [Fact]
    public async Task Y_Evidence_DocxEvidenceFoundIgnoringWhitespaceAndCaseIsKept()
    {
        await using var setup = await CreateAsync("soru-kagidi.docx");

        var question = await ParseOneAsync(setup, Question(1, answer: "B", evidence: "doğru   CEVAP:b", page: null, evidencePage: null));

        Assert.Equal("B", question.Answer);
        Assert.Equal("marked_on_paper", question.AnswerSource);
    }

    [Fact]
    public async Task Y_Evidence_TextLayerPdfRequiresEvidenceInText()
    {
        await using var setup = await CreateAsync();

        var kept = await ParseOneAsync(setup, Question(1, answer: "A", evidence: "Cevap: A"));
        var dropped = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "Doğru cevap: E"));

        Assert.Equal("A", kept.Answer);
        Assert.Equal(1, kept.AnswerEvidencePage);
        Assert.Null(dropped.Answer);
        Assert.Contains(dropped.Unreadable, item => item.Field == "answer" && item.Reason == "Kanıt kâğıtta bulunamadı.");
    }

    [Fact]
    public async Task Y_Evidence_ScannedPdfSkipsTextCheckButAppliesSourceAndLetterChecks()
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());

        var kept = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "Doğru cevap: E"));
        var noSource = await ParseOneAsync(setup, Question(1, answer: "E", source: "none"));
        var wrongLetter = await ParseOneAsync(setup, Question(1, answer: "E", evidence: "Doğru cevap: B"));

        Assert.Equal("E", kept.Answer);
        Assert.Null(noSource.Answer);
        Assert.Null(wrongLetter.Answer);
    }

    [Fact]
    public async Task Y_Evidence_AnswerTableLineIsAccepted()
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());

        var question = await ParseOneAsync(setup, Question(5, answer: "A", source: "answer_table", evidence: "5 | A"));

        Assert.Equal("A", question.Answer);
        Assert.Equal("answer_table", question.AnswerSource);
    }

    [Fact]
    public async Task Y_Evidence_PointsWithoutEvidenceAreDropped()
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());

        var question = await ParseOneAsync(setup, Question(1, points: 10, pointsEvidence: ""));

        Assert.Null(question.Points);
        Assert.Contains(question.Unreadable, item => item.Field == "points" && item.Reason == "Kâğıtta puan yazmıyor.");
    }

    [Fact]
    public async Task Y_Evidence_GeneralPointsStatementCountsAsEvidenceAndMissingTextDropsPoints()
    {
        await using var setup = await CreateAsync("soru-kagidi.docx");

        var general = await ParseOneAsync(setup, Question(1, answer: null, points: 20, pointsEvidence: "(20 puan)", page: null));
        var invented = await ParseOneAsync(setup, Question(1, answer: null, points: 4, pointsEvidence: "Her soru 4 puandır", page: null));

        Assert.Equal(20, general.Points);
        Assert.Null(invented.Points);
        Assert.Contains(invented.Unreadable, item => item.Field == "points" && item.Reason == "Puan kanıtı kâğıtta bulunamadı.");
    }

    [Fact]
    public async Task Y_Evidence_AuditCountsDroppedWithoutEvidenceAndNoContent()
    {
        await using var setup = await CreateAsync("tarama.pdf", ScannedPdf());
        setup.Ai.Respond = _ => Json(
            Question(1, answer: "E", source: "none"),
            Question(2, answer: "E", evidence: "Doğru cevap: A"),
            Question(3, answer: "A", evidence: "3-A"),
            Question(4, answer: "B", evidence: "GİZLİ-KANIT-B"));

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        var entry = await setup.Fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AiQuestionPaperParsed);
        Assert.Contains("KanıtsızDüşürülen=2", entry.NewValue);
        Assert.DoesNotContain("GİZLİ-KANIT", entry.NewValue + entry.OldValue);
    }

    [Fact]
    public async Task Y_Evidence_PromptAndSchemaRequireEvidenceAndForbidSolving()
    {
        await using var setup = await CreateAsync();

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        var request = Assert.Single(setup.Ai.Requests);
        Assert.Contains("ÇÖZME", request.SystemInstruction);
        Assert.Contains("answerEvidence", request.SystemInstruction);
        Assert.Contains("answerSource", request.JsonSchema);
        Assert.Contains("marked_on_paper", request.JsonSchema);
        Assert.Contains("answerEvidencePage", request.JsonSchema);
    }

    [Fact]
    public async Task K34_PdfIsAlwaysSentAsFileAndResultUsesSameParseModel()
    {
        await using var setup = await CreateAsync();

        var response = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        var request = Assert.Single(setup.Ai.Requests);
        Assert.Equal("application/pdf", request.Attachment!.MimeType);
        Assert.Equal(QuestionPaperFixtures.Read("soru-kagidi.pdf"), request.Attachment.Content);
        Assert.True(response.Result.Parsed);
        Assert.Equal(["A", "A"], response.Result.Questions.Select(item => item.Answer));
        Assert.Equal(1, response.Result.Questions[0].Page);
        Assert.Equal("sahte-model", response.Model);
        Assert.Contains("tahmin etme", request.SystemInstruction);
        Assert.Contains("BOŞ", request.SystemInstruction);
    }

    [Fact]
    public async Task K34_WordSendsTextWithImageMarkersAndImagesInOrder()
    {
        await using var setup = await CreateAsync("sekilli.docx", WordWithImages(3));

        var response = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        var request = Assert.Single(setup.Ai.Requests);
        Assert.Null(request.Attachment);
        Assert.Equal(3, request.ExtraAttachments!.Count);
        Assert.All(request.ExtraAttachments, item => Assert.Equal("image/png", item.MimeType));
        Assert.Contains("[GÖRSEL 1]", request.Prompt);
        Assert.Contains("[GÖRSEL 3]", request.Prompt);
        Assert.True(request.Prompt.IndexOf("[GÖRSEL 1]", StringComparison.Ordinal) < request.Prompt.IndexOf("[GÖRSEL 2]", StringComparison.Ordinal));
        Assert.Contains("Aşağıdaki şekle göre", request.Prompt);
        Assert.All(response.Result.Questions, item => Assert.Null(item.Page));
    }

    [Fact]
    public async Task K34_WordImagesBeyondTenAreDroppedWithWarning()
    {
        await using var setup = await CreateAsync("cok-gorsel.docx", WordWithImages(12));

        var response = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        Assert.Equal(AiQuestionPaperParser.MaximumImageCount, setup.Ai.Requests.Single().ExtraAttachments!.Count);
        Assert.Contains(response.Result.Warnings, item => item.Contains("2 görsel yapay zekâya gönderilmedi"));
    }

    [Fact]
    public async Task K34_AnswerMissingOnPaperStaysNullAndIsMarkedUnreadable()
    {
        await using var setup = await CreateAsync();
        setup.Ai.Respond = _ => Json(Question(1, answer: null, points: null));

        var question = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Questions.Single();

        Assert.Null(question.Answer);
        Assert.Null(question.Points);
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason.Length > 0);
        Assert.Contains(question.Unreadable, item => item.Field == "points");
    }

    [Fact]
    public async Task K34_ReportedUnreadableFieldIsKeptAndUnknownFieldIsDropped()
    {
        await using var setup = await CreateAsync();
        setup.Ai.Respond = _ => Json(Question(1, answer: null, unreadable: [new { field = "text", reason = "Denklem okunamadı" }, new { field = "bilinmeyen", reason = "x" }]));

        var question = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Questions.Single();

        Assert.Contains(question.Unreadable, item => item.Field == "text" && item.Reason == "Denklem okunamadı");
        Assert.DoesNotContain(question.Unreadable, item => item.Field == "bilinmeyen");
    }

    [Fact]
    public async Task K34_InvalidOptionLabelAndAnswerAreRejected()
    {
        await using var setup = await CreateAsync();
        setup.Ai.Respond = _ => Json(Question(1, answer: "F", label: "G"));

        var question = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Questions.Single();

        Assert.Equal(["B"], question.Options.Select(item => item.Label));
        Assert.Null(question.Answer);
        Assert.Contains(question.Unreadable, item => item.Field == "options" && item.Reason.Contains("Geçersiz şık etiketi"));
        Assert.Contains(question.Unreadable, item => item.Field == "answer" && item.Reason.Contains("Geçersiz cevap"));
    }

    [Fact]
    public async Task K34_DuplicateNumbersPointTotalAndCountMismatchProduceWarnings()
    {
        await using var setup = await CreateAsync();
        await setup.Fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 5, ("A", "AAAAA")));
        setup.Ai.Respond = _ => Json(Question(1, points: 30), Question(1, points: 30));

        var warnings = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Warnings;

        Assert.Contains(warnings, item => item.Contains("Yinelenen soru numaraları") && item.Contains('1'));
        Assert.Contains(warnings, item => item.Contains("Puanların toplamı 100 değil"));
        Assert.Contains(warnings, item => item.Contains("Soru sayısı uyuşmuyor") && item.Contains("cevap anahtarındaki"));
    }

    [Fact]
    public async Task K34_MatchingTotalsAndCountProduceNoWarning()
    {
        await using var setup = await CreateAsync();
        await setup.Fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AA")));

        var warnings = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Warnings;

        Assert.DoesNotContain(warnings, item => item.Contains("100") || item.Contains("uyuşmuyor"));
    }

    [Fact]
    public async Task K34_UnapprovedAiResultNeverReachesAnswerKey()
    {
        await using var setup = await CreateAsync();

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        Assert.Empty(await setup.Fixture.Context.QuestionPaperApprovals.ToListAsync());
        Assert.Empty(await setup.Fixture.Context.ExamAnswerKeys.ToListAsync());
        Assert.Empty(await setup.Fixture.Context.ExamQuestions.ToListAsync());
        Assert.Null((await setup.Papers.ListAsync(setup.Fixture.ExamId, default))!.Approval);
        Assert.Single(await setup.Fixture.Context.QuestionPaperAiParses.ToListAsync());
    }

    [Fact]
    public async Task K34_NewAiParseOverwritesPreviousStoredResult()
    {
        await using var setup = await CreateAsync();
        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);
        setup.Ai.Respond = _ => Json(Question(1), Question(2), Question(3));

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        var record = await setup.Fixture.Context.QuestionPaperAiParses.SingleAsync();
        Assert.Equal(3, JsonSerializer.Deserialize<QuestionPaperParseResult>(record.ResultJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Questions.Count);
    }

    [Fact]
    public async Task K34_ApprovalRecordsAiSourceAndModelWhenUnchanged()
    {
        await using var setup = await CreateAsync();
        setup.Ai.ModelName = "gemini-test";
        var parsed = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(parsed.Result.Questions), default))!;

        Assert.Equal(QuestionPaperParseSource.Ai, approval.Source);
        Assert.Equal("gemini-test", approval.AiModel);
        var stored = await setup.Fixture.Context.QuestionPaperApprovals.SingleAsync();
        Assert.Equal(QuestionPaperParseSource.Ai, stored.Source);
        Assert.Equal("gemini-test", stored.AiModel);
    }

    [Fact]
    public async Task K34_ApprovalRecordsManuallyEditedWhenUserChangesAiResult()
    {
        await using var setup = await CreateAsync();
        var parsed = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(parsed.Result.Questions, first => first.Answer = "B"), default))!;

        Assert.Equal(QuestionPaperParseSource.ManuallyEdited, approval.Source);
        Assert.Equal("sahte-model", approval.AiModel);
    }

    [Fact]
    public async Task K34_SourceFollowsComparisonNotClientClaim()
    {
        await using var setup = await CreateAsync();
        var rule = (await setup.Papers.PreviewAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(rule.Questions), default))!;

        Assert.Equal(QuestionPaperParseSource.Rule, approval.Source);
        Assert.Null(approval.AiModel);
    }

    [Fact]
    public async Task K34_RuleResultApprovedAfterAiParseStaysRuleSource()
    {
        await using var setup = await CreateAsync();
        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);
        var rule = (await setup.Papers.PreviewAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(rule.Questions), default))!;

        Assert.Equal(QuestionPaperParseSource.Rule, approval.Source);
    }

    [Fact]
    public async Task K34_ManualEntryWithoutAiIsManuallyEditedWithoutModel()
    {
        await using var setup = await CreateAsync();
        var rule = (await setup.Papers.PreviewAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(rule.Questions, first => first.Answer = "E"), default))!;

        Assert.Equal(QuestionPaperParseSource.ManuallyEdited, approval.Source);
        Assert.Null(approval.AiModel);
    }

    [Fact]
    public async Task K34_UnparseablePaperCanBeApprovedOnlyAfterAiResult()
    {
        await using var setup = await CreateAsync("bozuk.pdf", System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\nbozuk içerik"));
        Assert.False(setup.Upload.Paper.IsParseable);
        var request = new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Answer = "A" }] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, request, default));
        var parsed = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        var approval = (await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(parsed.Result.Questions), default))!;

        Assert.Equal(QuestionPaperParseSource.Ai, approval.Source);
    }

    [Fact]
    public async Task K34_EmptyAiResultIsNotStoredAndDoesNotUnlockApproval()
    {
        await using var setup = await CreateAsync("bozuk.pdf", System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\nbozuk içerik"));
        setup.Ai.Respond = _ => Json();

        var response = (await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;

        Assert.False(response.Result.Parsed);
        Assert.Empty(await setup.Fixture.Context.QuestionPaperAiParses.ToListAsync());
        var request = new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Answer = "A" }] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, request, default));
    }

    [Fact]
    public async Task K34_DisabledAiGivesClearMessageAndRuleAndManualPathsStillWork()
    {
        await using var setup = await CreateAsync();
        setup.Ai.IsConfigured = false;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default));

        Assert.Equal(AiMessages.NotConfigured, error.Message);
        Assert.Empty(setup.Ai.Requests);
        var preview = (await setup.Papers.PreviewAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!;
        Assert.True(preview.Result.Parsed);
        var approval = await setup.Papers.ApproveAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, Approve(preview.Result.Questions), default);
        Assert.NotNull(approval);
    }

    [Theory]
    [InlineData(AiFailure.QuotaExceeded)]
    [InlineData(AiFailure.Unavailable)]
    [InlineData(AiFailure.Timeout)]
    public async Task K34_AiFailureGivesMessageStoresNothingAndRuleParsingStillWorks(AiFailure failure)
    {
        await using var setup = await CreateAsync();
        setup.Ai.Failure = new AiClientException(failure, "Servis yanıt vermedi.");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default));

        Assert.Equal("Servis yanıt vermedi.", error.Message);
        Assert.Empty(await setup.Fixture.Context.QuestionPaperAiParses.ToListAsync());
        Assert.Empty(await setup.Fixture.Context.AuditEntries.Where(item => item.Action == AuditActions.AiQuestionPaperParsed).ToListAsync());
        Assert.True((await setup.Papers.PreviewAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default))!.Result.Parsed);
    }

    [Fact]
    public async Task K34_MalformedAiResponseIsRejectedWithMessage()
    {
        await using var setup = await CreateAsync();
        setup.Ai.Respond = _ => "{\"hatali\":true}";

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default));

        Assert.Equal(AiMessages.InvalidResponse, error.Message);
    }

    [Fact]
    public async Task K34_RequestCarriesNoStudentData()
    {
        await using var setup = await CreateAsync("sekilli.docx", WordWithImages(1));
        await setup.Fixture.AddStudentAsync("987654321", "A", "AB");

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        var request = Assert.Single(setup.Ai.Requests);
        var student = await setup.Fixture.Context.ImportedStudents.FirstAsync();
        var text = request.SystemInstruction + request.Prompt;
        Assert.DoesNotContain("987654321", text);
        Assert.DoesNotContain(student.FirstName, text);
        Assert.DoesNotContain(student.LastName, text);
    }

    [Fact]
    public async Task K34_AuditHasCountsAndTimingButNeverContent()
    {
        await using var setup = await CreateAsync();
        setup.Ai.Respond = _ => Json(Question(1, answer: null, text: "GİZLİ-SORU-METNİ"), Question(2));

        await setup.AiService.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default);

        var entry = await setup.Fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AiQuestionPaperParsed);
        Assert.Contains("Model=sahte-model", entry.NewValue);
        Assert.Contains("Soru=2", entry.NewValue);
        Assert.Contains("Okunamayan=", entry.NewValue);
        Assert.Contains("SüreMs=", entry.NewValue);
        Assert.DoesNotContain("GİZLİ-SORU-METNİ", entry.NewValue + entry.OldValue);
        Assert.Equal(setup.Fixture.CourseId, entry.CourseId);
    }

    [Fact]
    public async Task K34_OutsiderGetsNullAndNothingIsSentToAi()
    {
        await using var setup = await CreateAsync();
        var outsider = setup.Fixture.Outsider;
        var service = new QuestionPaperAiService(setup.Fixture.Context, new AccessPolicy(setup.Fixture.Context, outsider), outsider, setup.Ai, new AiQuestionPaperParser(setup.Ai), new AuditLog(setup.Fixture.Context, outsider));

        Assert.Null(await service.ParseAsync(setup.Fixture.ExamId, setup.Upload.Paper.Id, default));
        Assert.Empty(setup.Ai.Requests);
        Assert.Empty(await setup.Fixture.Context.QuestionPaperAiParses.ToListAsync());
    }

    [Fact]
    public async Task K34_UnknownPaperOrOtherExamGivesNull()
    {
        await using var setup = await CreateAsync();

        Assert.Null(await setup.AiService.ParseAsync(setup.Fixture.ExamId, Guid.NewGuid(), default));
        Assert.Null(await setup.AiService.ParseAsync(Guid.NewGuid(), setup.Upload.Paper.Id, default));
        Assert.Empty(setup.Ai.Requests);
    }
}
