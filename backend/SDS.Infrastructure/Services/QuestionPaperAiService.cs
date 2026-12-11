// Soru kâğıdını yapay zekâyla ayrıştırır; sonucu yalnız onay karşılaştırması için kâğıt sürümüne bağlı saklar ve içeriği denetim kaydına yazmaz.
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class QuestionPaperAiService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    ICurrentUser currentUser,
    IAiClient aiClient,
    IAiQuestionPaperParser parser,
    IAuditLog auditLog,
    ILogger<QuestionPaperAiService>? logger = null) : IQuestionPaperAiService
{
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);

    public async Task<QuestionPaperAiParseResponse?> ParseAsync(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınav için sınav kağıdı ayrıştırılamaz.");
        var paper = await dbContext.QuestionPaperVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == paperId && item.ExamId == examId, cancellationToken);
        if (paper is null) return null;
        if (!aiClient.IsConfigured) throw new InvalidOperationException(AiMessages.NotConfigured);

        var timer = Stopwatch.StartNew();
        QuestionPaperParseResult result;
        try
        {
            result = await parser.ParseAsync(paper.Content, paper.Format, cancellationToken);
        }
        catch (AiClientException exception)
        {
            logger?.LogWarning("Yapay zekâ sınav kağıdı ayrıştırması başarısız: Model={Model}; Sonuç={Failure}; SüreMs={Elapsed}", aiClient.ModelName, exception.Failure, timer.ElapsedMilliseconds);
            throw new InvalidOperationException(exception.Message);
        }

        timer.Stop();
        if (result.Parsed) result = await AddCountWarningAsync(examId, result, cancellationToken);
        var parsedAt = DateTime.UtcNow;
        if (result.Parsed) await StoreAsync(paperId, result, parsedAt, cancellationToken);
        var unreadable = result.Questions.Sum(item => item.Unreadable.Count);
        await auditLog.WriteAsync(
            AuditActions.AiQuestionPaperParsed,
            "Exam",
            examId,
            null,
            $"Model={aiClient.ModelName};Soru={result.Questions.Count};Okunamayan={unreadable};KanıtsızDüşürülen={result.DroppedWithoutEvidence};SüreMs={timer.ElapsedMilliseconds}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return new QuestionPaperAiParseResponse(aiClient.ModelName, parsedAt, result);
    }

    private async Task StoreAsync(Guid paperId, QuestionPaperParseResult result, DateTime parsedAt, CancellationToken cancellationToken)
    {
        var record = await dbContext.QuestionPaperAiParses.SingleOrDefaultAsync(item => item.QuestionPaperVersionId == paperId, cancellationToken);
        if (record is null)
        {
            record = new QuestionPaperAiParse { Id = Guid.NewGuid(), QuestionPaperVersionId = paperId };
            dbContext.QuestionPaperAiParses.Add(record);
        }

        record.ResultJson = JsonSerializer.Serialize(result, ContentOptions);
        record.Model = aiClient.ModelName;
        record.ParsedAt = parsedAt;
        record.ParsedByUserId = currentUser.Get().Id;
    }

    private async Task<QuestionPaperParseResult> AddCountWarningAsync(Guid examId, QuestionPaperParseResult result, CancellationToken cancellationToken)
    {
        var keyCount = await dbContext.ExamAnswerKeys.AsNoTracking()
            .Where(item => item.ExamId == examId)
            .Select(item => (int?)item.QuestionCount)
            .SingleOrDefaultAsync(cancellationToken);
        var source = "cevap anahtarındaki";
        var expected = keyCount is > 0 ? keyCount : null;
        if (expected is null)
        {
            var answers = await dbContext.OpticalExamRecords.AsNoTracking()
                .Where(item => item.ExamImport.ExamId == examId && item.IsValid && !item.IsAnswerKey)
                .Select(item => item.Answers)
                .Take(200)
                .ToListAsync(cancellationToken);
            var longest = answers.Select(item => item.TrimEnd().Length).DefaultIfEmpty(0).Max();
            expected = longest > 0 ? longest : null;
            source = "optik dosyadaki";
        }

        if (expected is null || expected == result.Questions.Count) return result;
        var warning = $"Soru sayısı uyuşmuyor: kâğıtta {result.Questions.Count} soru okundu, {source} soru sayısı {expected}.";
        return result with { Warnings = [.. result.Warnings, warning] };
    }
}
