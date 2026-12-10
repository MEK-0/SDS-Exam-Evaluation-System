// Tamamlanmış sınav için yapay zekâ taslağı üretir, öğretim elemanının onayladığı değerlendirme metnini saklar; onaysız taslak kaydedilmez.
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Application.Analysis;
using SDS.Application.ExamCommentary;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class ExamCommentaryService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    ICurrentUser currentUser,
    IAiClient aiClient,
    IAnalysisService analysisService,
    ICommentaryDraftStore draftStore,
    IAuditLog auditLog,
    ILogger<ExamCommentaryService>? logger = null) : IExamCommentaryService
{
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromHours(6);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string NotCompletedMessage = "Değerlendirme yalnızca tamamlanmış sınav için yazılabilir.";
    private const string NoDataMessage = "Sınav için yeterli analiz verisi yok.";

    public async Task<ExamCommentaryStateResponse?> GetAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, exam.CourseId, cancellationToken);
        var canEdit = await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken);
        var saved = await dbContext.ExamCommentaries.AsNoTracking().SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        return new ExamCommentaryStateResponse(
            exam.Status == ExamStatus.Completed,
            canEdit,
            aiClient.IsConfigured,
            aiClient.IsConfigured ? aiClient.ModelName : null,
            aiClient.IsConfigured ? null : AiMessages.NotConfigured,
            saved is null ? null : await ToResponseAsync(saved, cancellationToken));
    }

    public async Task<CommentaryDraftResponse?> DraftAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        if (exam.Status != ExamStatus.Completed) throw new InvalidOperationException(NotCompletedMessage);
        if (!aiClient.IsConfigured) throw new InvalidOperationException(AiMessages.NotConfigured);
        var user = currentUser.Get();
        if (!user.Id.HasValue) throw new UnauthorizedAccessException();
        var analysis = await analysisService.GetAsync(examId, null, cancellationToken);
        if (analysis is null) return null;
        var facts = CommentaryFactsBuilder.Build(analysis, await LoadQuestionTextsAsync(examId, cancellationToken));
        if (facts.Questions.Count == 0) throw new InvalidOperationException(NoDataMessage);

        var timer = Stopwatch.StartNew();
        string json;
        try
        {
            json = await aiClient.GenerateJsonAsync(CommentaryFactsBuilder.BuildRequest(facts), cancellationToken);
        }
        catch (AiClientException exception)
        {
            logger?.LogWarning("Yapay zekâ değerlendirme taslağı başarısız: Model={Model}; Sonuç={Failure}; SüreMs={Elapsed}", aiClient.ModelName, exception.Failure, timer.ElapsedMilliseconds);
            throw new InvalidOperationException(exception.Message);
        }
        timer.Stop();

        var returned = CommentaryValidator.Read(json);
        if (returned.Summary.Length == 0) throw new InvalidOperationException(AiMessages.InvalidResponse);
        var suggestions = CommentaryValidator.Validate(returned.Suggestions, facts);
        var text = CommentaryWorkflow.Normalize(CommentaryValidator.Compose(returned.Summary, suggestions));
        var draftId = draftStore.Add(new CommentaryDraftEntry(examId, user.Id.Value, CommentaryWorkflow.Hash(text), aiClient.ModelName, suggestions, DateTime.UtcNow.Add(DraftLifetime)));
        await auditLog.WriteAsync(
            AuditActions.AiCommentaryGenerated,
            "Exam",
            examId,
            null,
            $"Model={aiClient.ModelName};Soru={facts.Questions.Count};Öneri={suggestions.Count};SüreMs={timer.ElapsedMilliseconds}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        logger?.LogInformation("Yapay zekâ değerlendirme taslağı üretildi: Model={Model}; Soru={Questions}; Öneri={Count}; SüreMs={Elapsed}", aiClient.ModelName, facts.Questions.Count, suggestions.Count, timer.ElapsedMilliseconds);
        return new CommentaryDraftResponse(draftId, aiClient.ModelName, text, suggestions);
    }

    public async Task<CommentaryResponse?> SaveAsync(Guid examId, SaveCommentaryRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        if (exam.Status != ExamStatus.Completed) throw new InvalidOperationException(NotCompletedMessage);
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        var user = currentUser.Get();
        if (!user.Id.HasValue) throw new UnauthorizedAccessException();
        var text = CommentaryWorkflow.Normalize(request.Text);
        if (text.Length == 0) throw new ArgumentException("Değerlendirme metni boş bırakılamaz.");

        var existing = await dbContext.ExamCommentaries.SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var stored = existing is null ? null : new StoredCommentary(existing.Source, existing.Text, existing.ModelName, existing.SuggestionsJson);
        var (source, model, suggestions) = CommentaryWorkflow.ResolveOrigin(draftStore, request.DraftId, text, stored, examId, user.Id.Value, aiClient.ModelName);
        var now = DateTime.UtcNow;
        var oldValue = existing is null ? null : $"Kaynak={existing.Source}";
        if (existing is null)
        {
            existing = new ExamCommentary { Id = Guid.NewGuid(), ExamId = examId, CreatedByUserId = user.Id, CreatedAt = now };
            dbContext.ExamCommentaries.Add(existing);
        }
        existing.Text = text;
        existing.Source = source;
        existing.ModelName = model;
        existing.SuggestionsJson = CommentaryWorkflow.WriteSuggestions(suggestions);
        existing.ApprovedByUserId = user.Id;
        existing.ApprovedAt = now;
        await auditLog.WriteAsync(
            AuditActions.ExamCommentarySaved,
            "Exam",
            examId,
            oldValue,
            $"Kaynak={source};Model={model ?? "-"};Uzunluk={text.Length}",
            null,
            cancellationToken,
            new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(existing, cancellationToken);
    }

    private async Task<Exam?> GetEditableExamAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null) return null;
        return await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken) ? exam : null;
    }

    private async Task<IReadOnlyDictionary<int, string>> LoadQuestionTextsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var json = await dbContext.QuestionPaperApprovals.AsNoTracking()
            .Where(item => item.QuestionPaperVersion.ExamId == examId)
            .OrderByDescending(item => item.ApprovedAt)
            .Select(item => item.QuestionsJson)
            .FirstOrDefaultAsync(cancellationToken);
        if (json is null) return new Dictionary<int, string>();
        var questions = JsonSerializer.Deserialize<List<ApprovedQuestion>>(json, JsonOptions) ?? [];
        var texts = new Dictionary<int, string>();
        foreach (var question in questions)
        {
            var text = CommentaryFactsBuilder.TrimQuestionText(question.Text);
            if (text is not null) texts[question.Number] = text;
        }
        return texts;
    }

    private async Task<CommentaryResponse> ToResponseAsync(ExamCommentary item, CancellationToken cancellationToken)
    {
        var names = await CommentaryWorkflow.LoadNamesAsync(dbContext, [item.CreatedByUserId, item.ApprovedByUserId], cancellationToken);
        return new CommentaryResponse(
            item.Text,
            CommentaryWorkflow.ReadSuggestions(item.SuggestionsJson),
            item.Source.ToString(),
            item.ModelName,
            CommentaryWorkflow.NameOf(item.CreatedByUserId, names),
            CommentaryWorkflow.NameOf(item.ApprovedByUserId, names),
            item.CreatedAt,
            item.ApprovedAt);
    }
}
