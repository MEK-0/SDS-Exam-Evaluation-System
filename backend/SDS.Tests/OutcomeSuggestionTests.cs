// Yapay zekâ ÖÇ önerisinin üretimini, doğrulamasını, gizliliğini, kapalı durumunu, hata mesajlarını ve onaysız kayıt yapılmamasını FakeAiClient ile doğrular.
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AiSuggestions;
using SDS.Application.LearningOutcomes;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Importing;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class OutcomeSuggestionTests
{
    private sealed record Setup(ScoringFixture Fixture, FakeAiClient Client, string[] Codes, int QuestionCount);

    private static OutcomeSuggestionService Service(ScoringFixture fixture, IAiClient client, ICurrentUser? user = null)
    {
        var actor = user ?? fixture.Instructor;
        var access = new AccessPolicy(fixture.Context, actor);
        var outcomes = new LearningOutcomeService(fixture.Context, access, new AuditLog(fixture.Context, actor));
        return new OutcomeSuggestionService(fixture.Context, access, client, new QuestionPaperParser(), outcomes, new AuditLog(fixture.Context, actor));
    }

    private static async Task<Setup> PrepareAsync(bool uploadPaper = true)
    {
        var fixture = await ScoringFixture.CreateAsync();
        var parsed = await new QuestionPaperParser().ParseAsync(QuestionPaperFixtures.Read("soru-kagidi.pdf"), QuestionPaperFormat.Pdf, default);
        var count = parsed.Questions.Max(item => item.Number);
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, count, ("A", new string('A', count))));
        var codes = new string[2];
        var descriptions = new[] { "Sıralama algoritmalarını açıklar", "Veri yapılarını karşılaştırır" };
        for (var index = 0; index < descriptions.Length; index++)
        {
            var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = descriptions[index] }, default);
            codes[index] = outcome!.Code;
        }
        if (uploadPaper) await UploadAsync(fixture, QuestionPaperFixtures.Read("soru-kagidi.pdf"));
        return new Setup(fixture, new FakeAiClient(), codes, count);
    }

    private static async Task UploadAsync(ScoringFixture fixture, byte[] bytes)
    {
        var user = fixture.Instructor;
        var service = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));
        await service.UploadAsync(fixture.ExamId, new MemoryStream(bytes), "soru-kagidi.pdf", default);
    }

    private static string Json(params object[] questions)
    {
        return JsonSerializer.Serialize(new { questions });
    }

    private static object Row(int number, string[] codes, decimal confidence = 0.8m, string reason = "Soru bu çıktıyı ölçer.")
    {
        return new { questionNumber = number, outcomeCodes = codes, confidence, reason };
    }

    [Fact]
    public async Task IP10_SuggestsOutcomesAndRecordsGeneratedAuditWithoutPromptText()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(Row(1, [setup.Codes[0]], 0.9m), Row(2, [setup.Codes[1]], 0.6m, "İkinci çıktıya uygun."));

        var response = (await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default))!;

        Assert.Equal("sahte-model", response.Model);
        Assert.Equal(2, response.Suggestions.Count);
        Assert.Equal([setup.Codes[0]], response.Suggestions[0].OutcomeCodes);
        Assert.Equal(0.9m, response.Suggestions[0].Confidence);
        Assert.Equal("İkinci çıktıya uygun.", response.Suggestions[1].Reason);
        var audit = await fixture.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.AiSuggestionGenerated);
        Assert.Contains("Model=sahte-model", audit.NewValue);
        Assert.Contains("Öneri=2", audit.NewValue);
        Assert.Contains("SüreMs=", audit.NewValue);
        Assert.DoesNotContain("Hızlı sıralama", audit.NewValue);
        Assert.DoesNotContain("Sıralama algoritmalarını", audit.NewValue);
    }

    [Fact]
    public async Task IP10_UnknownOutcomeCodesAndQuestionNumbersAreDropped()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(
            Row(1, [setup.Codes[0], "YOK-99"]),
            Row(2, ["YOK-1"]),
            Row(setup.QuestionCount + 5, [setup.Codes[1]]),
            Row(0, [setup.Codes[1]]),
            Row(1, [setup.Codes[1]]));

        var response = (await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default))!;

        var only = Assert.Single(response.Suggestions);
        Assert.Equal(1, only.QuestionNumber);
        Assert.Equal([setup.Codes[0]], only.OutcomeCodes);
        Assert.True(response.UnmatchedQuestionCount >= 2);
        Assert.Equal($"{response.UnmatchedQuestionCount} soru eşleştirilemedi", response.Warning);
    }

    [Fact]
    public async Task IP10_MismatchedQuestionCountsAreCountedAsUnmatched()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var numbers = Enumerable.Range(1, setup.QuestionCount).Select(number => Row(number, [setup.Codes[0]])).Append(Row(setup.QuestionCount + 1, [setup.Codes[0]])).ToArray();
        setup.Client.Respond = _ => Json(numbers);

        var response = (await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default))!;

        Assert.Equal(1, response.UnmatchedQuestionCount);
        Assert.Equal("1 soru eşleştirilemedi", response.Warning);
        Assert.Equal(setup.QuestionCount, response.Suggestions.Count);
    }

    [Fact]
    public async Task IP10_NoWarningWhenQuestionNumbersMatchExactly()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(Enumerable.Range(1, setup.QuestionCount).Select(number => Row(number, [setup.Codes[0]])).ToArray());

        var response = (await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default))!;

        Assert.Equal(0, response.UnmatchedQuestionCount);
        Assert.Null(response.Warning);
    }

    [Fact]
    public async Task IP10_FeatureIsOffWithoutKeyAndManualMappingStillWorks()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var closed = new NoopAiClient("gemini-flash-latest");
        var service = Service(fixture, closed);

        var status = (await service.GetStatusAsync(fixture.ExamId, default))!;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SuggestAsync(fixture.ExamId, default));

        Assert.False(status.IsConfigured);
        Assert.Null(status.Model);
        Assert.Equal(AiMessages.NotConfigured, status.Message);
        Assert.True(status.HasQuestionPaper);
        Assert.Equal(AiMessages.NotConfigured, failure.Message);
        var page = (await fixture.Outcomes.GetExamPageAsync(fixture.ExamId, default))!;
        var saved = await fixture.Outcomes.SaveOutcomeMappingsAsync(
            fixture.ExamId,
            new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = page.Outcomes.First().Id, QuestionNumbers = [1] }] },
            default);
        Assert.NotNull(saved);
    }

    [Fact]
    public async Task IP10_StatusReportsModelAndPaperWhenConfigured()
    {
        var setup = await PrepareAsync(uploadPaper: false);
        await using var fixture = setup.Fixture;

        var status = (await Service(fixture, setup.Client).GetStatusAsync(fixture.ExamId, default))!;

        Assert.True(status.IsConfigured);
        Assert.Equal("sahte-model", status.Model);
        Assert.False(status.HasQuestionPaper);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default));
    }

    [Fact]
    public async Task IP10_SuggestionsDoNotChangeMappingsUntilTeacherSaves()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => Json(Row(1, [setup.Codes[0]]), Row(2, [setup.Codes[1]]));
        var before = await fixture.Context.QuestionLearningOutcomes.AsNoTracking().CountAsync();

        await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default);

        Assert.Equal(before, await fixture.Context.QuestionLearningOutcomes.AsNoTracking().CountAsync());
        Assert.Empty(fixture.Context.ChangeTracker.Entries<QuestionLearningOutcome>().Where(item => item.State != EntityState.Unchanged));
        Assert.Equal(0, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.AiSuggestionAccepted));
    }

    [Fact]
    public async Task IP10_RequestContainsNoStudentOrInstructorData()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var import = await fixture.Context.ExamImports.SingleAsync(item => item.ExamId == fixture.ExamId);
        fixture.Context.ImportedStudents.Add(new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "987654321", FirstName = "Gizlisoyad", LastName = "Gizliad", SourceFileName = "sinif.xlsx", RowNumber = 2 });
        await fixture.Context.SaveChangesAsync();
        var instructor = await fixture.Context.Users.AsNoTracking().SingleAsync(item => item.Id == fixture.UserId);
        setup.Client.Respond = _ => Json(Row(1, [setup.Codes[0]]));

        await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default);

        var request = Assert.Single(setup.Client.Requests);
        var sent = request.SystemInstruction + request.Prompt + request.JsonSchema;
        Assert.DoesNotContain("987654321", sent);
        Assert.DoesNotContain("Gizlisoyad", sent);
        Assert.DoesNotContain("Gizliad", sent);
        Assert.DoesNotContain(instructor.DisplayName, sent);
        Assert.DoesNotContain(instructor.Username, sent);
        Assert.Contains("Hızlı sıralama", sent);
        Assert.Contains(setup.Codes[0], sent);
        Assert.Contains("Veri yapılarını karşılaştırır", sent);
        Assert.Null(request.Attachment);
    }

    [Fact]
    public async Task IP10_PaperWithoutReadableTextIsSentAsPdfAttachment()
    {
        var setup = await PrepareAsync(uploadPaper: false);
        await using var fixture = setup.Fixture;
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.A4);
        var scanned = builder.Build();
        await UploadAsync(fixture, scanned);
        setup.Client.Respond = _ => Json(Row(1, [setup.Codes[0]]), Row(2, [setup.Codes[1]]));

        var response = (await Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default))!;

        var request = Assert.Single(setup.Client.Requests);
        Assert.NotNull(request.Attachment);
        Assert.Equal("application/pdf", request.Attachment!.MimeType);
        Assert.Equal(scanned, request.Attachment.Content);
        Assert.Equal(2, response.Suggestions.Count);
        var audit = await fixture.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.AiSuggestionGenerated);
        Assert.Contains("Kaynak=PDF", audit.NewValue);
    }

    [Theory]
    [InlineData(AiFailure.QuotaExceeded)]
    [InlineData(AiFailure.Timeout)]
    [InlineData(AiFailure.Rejected)]
    [InlineData(AiFailure.Unavailable)]
    [InlineData(AiFailure.InvalidResponse)]
    public async Task IP10_ClientFailuresBecomeReadableMessagesAndWriteNoAudit(AiFailure failure)
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var messages = new[]
        {
            (AiFailure.QuotaExceeded, AiMessages.Quota),
            (AiFailure.Timeout, AiMessages.Timeout),
            (AiFailure.Rejected, AiMessages.Rejected),
            (AiFailure.Unavailable, AiMessages.Unavailable),
            (AiFailure.InvalidResponse, AiMessages.InvalidResponse)
        };
        var message = messages.Single(item => item.Item1 == failure).Item2;
        setup.Client.Failure = new AiClientException(failure, message);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default));

        Assert.Equal(message, thrown.Message);
        Assert.Contains("kota", AiMessages.Quota);
        Assert.Equal(0, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.AiSuggestionGenerated));
    }

    [Theory]
    [InlineData("bu json değil")]
    [InlineData("{\"baska\":1}")]
    [InlineData("{\"questions\":[{\"questionNumber\":\"x\"}]}")]
    public async Task IP10_MalformedModelJsonIsRejectedWithReadableMessage(string json)
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        setup.Client.Respond = _ => json;

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default));

        Assert.Equal(AiMessages.InvalidResponse, thrown.Message);
    }

    [Fact]
    public async Task IP10_OnlyCourseStaffCanUseSuggestionsAndCompletedExamIsRejected()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;
        var outsider = Service(fixture, setup.Client, fixture.Outsider);

        Assert.Null(await outsider.SuggestAsync(fixture.ExamId, default));
        Assert.Null(await outsider.GetStatusAsync(fixture.ExamId, default));
        Assert.False(await outsider.RecordAcceptedAsync(fixture.ExamId, new AcceptedSuggestionsRequest { AcceptedCount = 1 }, default));
        Assert.Empty(setup.Client.Requests);
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, setup.Client).SuggestAsync(fixture.ExamId, default));
    }

    [Fact]
    public async Task IP10_AcceptedCountsAreWrittenToAuditWithModelName()
    {
        var setup = await PrepareAsync();
        await using var fixture = setup.Fixture;

        var recorded = await Service(fixture, setup.Client).RecordAcceptedAsync(fixture.ExamId, new AcceptedSuggestionsRequest { AcceptedCount = 5, ChangedCount = 2 }, default);

        Assert.True(recorded);
        var audit = await fixture.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.AiSuggestionAccepted);
        Assert.Equal("Model=sahte-model;Kabul=5;Değiştirilen=2", audit.NewValue);
        Assert.Equal(fixture.CourseId, audit.CourseId);
    }
}
