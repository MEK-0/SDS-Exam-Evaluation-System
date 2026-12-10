// Tamamlanmış sınav için yapay zekâ taslağı üretir, öğretim elemanının onayladığı değerlendirme metnini saklar; onaysız taslak kaydedilmez.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
        var text = Normalize(CommentaryValidator.Compose(returned.Summary, suggestions));
        var draftId = draftStore.Add(new CommentaryDraftEntry(examId, user.Id.Value, Hash(text), aiClient.ModelName, suggestions, DateTime.UtcNow.Add(DraftLifetime)));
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

    public async Task<ExamCommentaryResponse?> SaveAsync(Guid examId, SaveCommentaryRequest request, CancellationToken cancellationToken)
    {
        var exam = await GetEditableExamAsync(examId, cancellationToken);
        if (exam is null) return null;
        if (exam.Status != ExamStatus.Completed) throw new InvalidOperationException(NotCompletedMessage);
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        var user = currentUser.Get();
        if (!user.Id.HasValue) throw new UnauthorizedAccessException();
        var text = Normalize(request.Text);
        if (text.Length == 0) throw new ArgumentException("Değerlendirme metni boş bırakılamaz.");

        var existing = await dbContext.ExamCommentaries.SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var (source, model, suggestions) = ResolveOrigin(request.DraftId, text, existing, examId, user.Id.Value);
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
        existing.SuggestionsJson = JsonSerializer.Serialize(suggestions, JsonOptions);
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

    private (CommentarySource Source, string? Model, IReadOnlyList<CommentarySuggestion> Suggestions) ResolveOrigin(
        Guid? draftId,
        string text,
        ExamCommentary? existing,
        Guid examId,
        Guid userId)
    {
        if (draftId.HasValue)
        {
            var draft = draftStore.Find(draftId.Value, examId, userId);
            if (draft is null) return (CommentarySource.AiEdited, aiClient.ModelName, []);
            return (Hash(text) == draft.TextHash ? CommentarySource.Ai : CommentarySource.AiEdited, draft.Model, draft.Suggestions);
        }
        if (existing is null || existing.Source == CommentarySource.Manual) return (CommentarySource.Manual, null, []);
        var source = existing.Text == text ? existing.Source : CommentarySource.AiEdited;
        return (source, existing.ModelName, ReadSuggestions(existing.SuggestionsJson));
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

    private async Task<ExamCommentaryResponse> ToResponseAsync(ExamCommentary item, CancellationToken cancellationToken)
    {
        var ids = new[] { item.CreatedByUserId, item.ApprovedByUserId }.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        var names = await dbContext.Users.AsNoTracking().Where(user => ids.Contains(user.Id)).ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);
        return new ExamCommentaryResponse(
            item.Text,
            ReadSuggestions(item.SuggestionsJson),
            item.Source.ToString(),
            item.ModelName,
            NameOf(item.CreatedByUserId, names),
            NameOf(item.ApprovedByUserId, names),
            item.CreatedAt,
            item.ApprovedAt);
    }

    private static string NameOf(Guid? id, IReadOnlyDictionary<Guid, string> names)
    {
        return id.HasValue && names.TryGetValue(id.Value, out var name) ? name : "-";
    }

    private static IReadOnlyList<CommentarySuggestion> ReadSuggestions(string json)
    {
        return JsonSerializer.Deserialize<List<CommentarySuggestion>>(json, JsonOptions) ?? [];
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
    }

    private static string Hash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
