// Soru kâğıdındaki sorular için dersin öğrenme çıktılarını yapay zekâyla önerir; öneriyi doğrular ve hiçbir eşleştirmeyi kendiliğinden kaydetmez.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Application.LearningOutcomes;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class OutcomeSuggestionService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    IAiClient aiClient,
    IQuestionPaperParser parser,
    ILearningOutcomeService outcomeService,
    IAuditLog auditLog,
    ILogger<OutcomeSuggestionService>? logger = null) : IOutcomeSuggestionService
{
    private const int MaximumQuestionTextLength = 2000;
    private const int MaximumReasonLength = 300;
    private const string NoPaperMessage = "Önce sınav kağıdı yükleyin.";
    private const string NoOutcomeMessage = "Dersin öğrenme çıktısı tanımlı değil.";
    private const string SystemInstruction =
        "Sen bir ölçme-değerlendirme asistanısın. Verilen her sınav sorusunu yalnızca sana verilen öğrenme çıktısı (ÖÇ) kodlarından "
        + "birine ya da birkaçına eşle. Listede olmayan kod üretme. Her soru için 0 ile 1 arasında güven puanı ve Türkçe tek cümlelik gerekçe yaz. "
        + "Emin değilsen düşük güven ver.";
    private const string Schema =
        """
        {"type":"object","properties":{"questions":{"type":"array","items":{"type":"object","properties":{"questionNumber":{"type":"integer"},"outcomeCodes":{"type":"array","items":{"type":"string"}},"confidence":{"type":"number"},"reason":{"type":"string"}},"required":["questionNumber","outcomeCodes","confidence","reason"]}}},"required":["questions"]}
        """;

    public async Task<OutcomeSuggestionStatusResponse?> GetStatusAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        var referenceCode = QuestionPaperBooklets.ReferenceCode(await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken));
        var hasPaper = await dbContext.QuestionPaperVersions.AsNoTracking().AnyAsync(item => item.ExamId == examId && (item.BookletCode == null || item.BookletCode == referenceCode), cancellationToken);
        return new OutcomeSuggestionStatusResponse(
            aiClient.IsConfigured,
            aiClient.IsConfigured ? aiClient.ModelName : null,
            hasPaper,
            aiClient.IsConfigured ? null : AiMessages.NotConfigured);
    }

    public async Task<OutcomeSuggestionResponse?> SuggestAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        if (!aiClient.IsConfigured) throw new InvalidOperationException(AiMessages.NotConfigured);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınav için öneri üretilemez.");
        var referenceCode = QuestionPaperBooklets.ReferenceCode(await QuestionPaperBooklets.LoadCodesAsync(dbContext, examId, cancellationToken));
        var paper = await dbContext.QuestionPaperVersions.AsNoTracking()
            .Where(item => item.ExamId == examId && (item.BookletCode == null || item.BookletCode == referenceCode))
            .OrderByDescending(item => item.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);
        if (paper is null) throw new InvalidOperationException(NoPaperMessage);
        var page = await outcomeService.GetExamPageAsync(examId, cancellationToken);
        if (page is null) return null;
        if (page.Outcomes.Count == 0) throw new InvalidOperationException(NoOutcomeMessage);

        var request = await BuildRequestAsync(paper, page, cancellationToken);
        var timer = Stopwatch.StartNew();
        string json;
        try
        {
            json = await aiClient.GenerateJsonAsync(request, cancellationToken);
        }
        catch (AiClientException exception)
        {
            logger?.LogWarning("Yapay zekâ önerisi başarısız: Model={Model}; Sonuç={Failure}; SüreMs={Elapsed}", aiClient.ModelName, exception.Failure, timer.ElapsedMilliseconds);
            throw new InvalidOperationException(exception.Message);
        }
        timer.Stop();

        var returned = ReadReturned(json);
        var suggestions = Validate(returned, page.Outcomes.Select(item => item.Code).ToList(), page.QuestionCount);
        var unmatched = CountUnmatched(returned.Select(item => item.QuestionNumber), page.QuestionCount);
        var source = request.Attachment is null ? "Metin" : "PDF";
        await auditLog.WriteAsync(
            AuditActions.AiSuggestionGenerated,
            "Exam",
            examId,
            null,
            $"Model={aiClient.ModelName};Kaynak={source};Soru={page.QuestionCount};Öneri={suggestions.Count};SüreMs={timer.ElapsedMilliseconds}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        logger?.LogInformation("Yapay zekâ önerisi üretildi: Model={Model}; Soru={Questions}; Öneri={Count}; SüreMs={Elapsed}", aiClient.ModelName, page.QuestionCount, suggestions.Count, timer.ElapsedMilliseconds);
        var warning = unmatched > 0 ? $"{unmatched} soru eşleştirilemedi" : null;
        return new OutcomeSuggestionResponse(aiClient.ModelName, suggestions, unmatched, warning);
    }

    public async Task<bool> RecordAcceptedAsync(Guid examId, AcceptedSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetExamAsync(examId, cancellationToken);
        if (exam is null) return false;
        await auditLog.WriteAsync(
            AuditActions.AiSuggestionAccepted,
            "Exam",
            examId,
            null,
            $"Model={aiClient.ModelName};Kabul={request.AcceptedCount};Değiştirilen={request.ChangedCount}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<Exam?> GetExamAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        return await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken) ? exam : null;
    }

    private async Task<AiJsonRequest> BuildRequestAsync(QuestionPaperVersion paper, LearningOutcomePageResponse page, CancellationToken cancellationToken)
    {
        var outcomes = string.Join("\n", page.Outcomes.Select(item => $"{item.Code}: {item.Description}"));
        var parsed = await parser.ParseAsync(paper.Content, paper.Format, cancellationToken);
        var questions = parsed.Parsed ? parsed.Questions.Where(item => !string.IsNullOrWhiteSpace(item.Text)).ToList() : [];
        if (questions.Count > 0)
        {
            var prompt = $"Öğrenme çıktıları:\n{outcomes}\n\nSorular:\n{FormatQuestions(questions)}";
            return new AiJsonRequest(SystemInstruction, prompt, Schema);
        }
        if (paper.Format != QuestionPaperFormat.Pdf) throw new InvalidOperationException("Sınav kağıdından soru metni okunamadı.");
        var pdfPrompt = $"Öğrenme çıktıları:\n{outcomes}\n\nEkli PDF bir sınav kağıdıdır. Kağıttaki her soruyu numarasıyla oku ve eşle.";
        return new AiJsonRequest(SystemInstruction, pdfPrompt, Schema, new AiAttachment(paper.Content, "application/pdf"));
    }

    private static string FormatQuestions(IReadOnlyList<ParsedPaperQuestion> questions)
    {
        var builder = new StringBuilder();
        foreach (var question in questions)
        {
            var text = question.Text!.Length > MaximumQuestionTextLength ? question.Text[..MaximumQuestionTextLength] : question.Text;
            builder.AppendLine($"Soru {question.Number}: {text}");
            foreach (var option in question.Options.Where(item => !string.IsNullOrWhiteSpace(item.Text))) builder.AppendLine($"  {option.Label}) {option.Text}");
        }
        return builder.ToString();
    }

    private static List<ReturnedQuestion> ReadReturned(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var result = new List<ReturnedQuestion>();
            foreach (var item in document.RootElement.GetProperty("questions").EnumerateArray())
            {
                var codes = item.GetProperty("outcomeCodes").EnumerateArray().Select(code => code.GetString() ?? string.Empty).ToList();
                result.Add(new ReturnedQuestion(
                    item.GetProperty("questionNumber").GetInt32(),
                    codes,
                    item.GetProperty("confidence").GetDecimal(),
                    item.GetProperty("reason").GetString() ?? string.Empty));
            }
            return result;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException(AiMessages.InvalidResponse);
        }
    }

    private static List<OutcomeSuggestion> Validate(IReadOnlyList<ReturnedQuestion> returned, IReadOnlyList<string> knownCodes, int questionCount)
    {
        var lookup = knownCodes.GroupBy(item => item.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var result = new List<OutcomeSuggestion>();
        foreach (var item in returned.OrderBy(entry => entry.QuestionNumber))
        {
            if (item.QuestionNumber < 1 || item.QuestionNumber > questionCount) continue;
            if (result.Any(entry => entry.QuestionNumber == item.QuestionNumber)) continue;
            var codes = item.Codes
                .Select(code => lookup.GetValueOrDefault(code.Trim()))
                .Where(code => code is not null)
                .Select(code => code!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (codes.Count == 0) continue;
            var reason = item.Reason.Trim();
            if (reason.Length > MaximumReasonLength) reason = reason[..MaximumReasonLength];
            result.Add(new OutcomeSuggestion(item.QuestionNumber, codes, Math.Clamp(item.Confidence, 0m, 1m), reason));
        }
        return result;
    }

    private static int CountUnmatched(IEnumerable<int> paperNumbers, int questionCount)
    {
        var paper = paperNumbers.Distinct().ToHashSet();
        var key = Enumerable.Range(1, questionCount).ToHashSet();
        return paper.Except(key).Count() + key.Except(paper).Count();
    }

    private sealed record ReturnedQuestion(int QuestionNumber, IReadOnlyList<string> Codes, decimal Confidence, string Reason);
}
