// Dönemlik ders için yapay zekâ taslağı üretir, öğretim elemanının onayladığı dönem değerlendirmesini saklar; onaysız taslak kaydedilmez, kapalı dönemde değişmez.
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Application.ExamCommentary;
using SDS.Application.GradingPolicies;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TermCommentaryService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    ICurrentUser currentUser,
    IAiClient aiClient,
    ITermAnalysisService termAnalysis,
    ITermComparisonService termComparison,
    ICommentaryDraftStore draftStore,
    IAuditLog auditLog,
    IGradingPolicyReader? policyReader = null,
    ILogger<TermCommentaryService>? logger = null) : ITermCommentaryService
{
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromHours(6);
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<TermCommentaryStateResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var course = await dbContext.Courses.AsNoTracking().SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        var saved = await dbContext.TermCommentaries.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        return new TermCommentaryStateResponse(
            await accessPolicy.CanEditCourseAsync(courseId, cancellationToken),
            !await TermWriteGuard.IsOpenAsync(dbContext, courseId, cancellationToken) || await TermWriteGuard.IsReportLockedAsync(dbContext, courseId, cancellationToken),
            aiClient.IsConfigured,
            aiClient.IsConfigured ? aiClient.ModelName : null,
            aiClient.IsConfigured ? null : AiMessages.NotConfigured,
            saved is null ? null : await ToResponseAsync(saved, cancellationToken));
    }

    public async Task<CommentaryDraftResponse?> DraftAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await GetEditableCourseAsync(courseId, cancellationToken);
        if (course is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, courseId, cancellationToken);
        if (!aiClient.IsConfigured) throw new InvalidOperationException(AiMessages.NotConfigured);
        var user = currentUser.Get();
        if (!user.Id.HasValue) throw new UnauthorizedAccessException();
        var term = await termAnalysis.GetAsync(courseId, cancellationToken);
        if (term is null) return null;
        var facts = await BuildFactsAsync(course, term, cancellationToken);

        var timer = Stopwatch.StartNew();
        string json;
        try
        {
            json = await aiClient.GenerateJsonAsync(TermCommentaryFactsBuilder.BuildRequest(facts), cancellationToken);
        }
        catch (AiClientException exception)
        {
            logger?.LogWarning("Yapay zekâ dönem değerlendirmesi başarısız: Model={Model}; Sonuç={Failure}; SüreMs={Elapsed}", aiClient.ModelName, exception.Failure, timer.ElapsedMilliseconds);
            throw new InvalidOperationException(exception.Message);
        }
        timer.Stop();

        var returned = CommentaryValidator.Read(json);
        if (returned.Summary.Length == 0) throw new InvalidOperationException(AiMessages.InvalidResponse);
        var suggestions = TermCommentaryValidator.Validate(returned.Suggestions, facts);
        var text = CommentaryWorkflow.Normalize(CommentaryValidator.Compose(returned.Summary, suggestions, returned.Strengths, returned.Weaknesses));
        var draftId = draftStore.Add(new CommentaryDraftEntry(courseId, user.Id.Value, CommentaryWorkflow.Hash(text), aiClient.ModelName, suggestions, DateTime.UtcNow.Add(DraftLifetime)));
        await auditLog.WriteAsync(
            AuditActions.AiTermCommentaryGenerated,
            "Course",
            courseId,
            null,
            $"Model={aiClient.ModelName};ÖÇ={facts.Outcomes.Count};Öneri={suggestions.Count};SüreMs={timer.ElapsedMilliseconds}",
            null,
            cancellationToken,
            new AuditContext(CourseId: courseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        logger?.LogInformation("Yapay zekâ dönem değerlendirmesi üretildi: Model={Model}; ÖÇ={Outcomes}; Öneri={Count}; SüreMs={Elapsed}", aiClient.ModelName, facts.Outcomes.Count, suggestions.Count, timer.ElapsedMilliseconds);
        return new CommentaryDraftResponse(draftId, aiClient.ModelName, text, suggestions);
    }

    public async Task<CommentaryResponse?> SaveAsync(Guid courseId, SaveCommentaryRequest request, CancellationToken cancellationToken)
    {
        var course = await GetEditableCourseAsync(courseId, cancellationToken);
        if (course is null) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, courseId, cancellationToken);
        var user = currentUser.Get();
        if (!user.Id.HasValue) throw new UnauthorizedAccessException();
        var text = CommentaryWorkflow.Normalize(request.Text);
        if (text.Length == 0) throw new ArgumentException("Değerlendirme metni boş bırakılamaz.");

        var existing = await dbContext.TermCommentaries.SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        var stored = existing is null ? null : new StoredCommentary(existing.Source, existing.Text, existing.ModelName, existing.SuggestionsJson);
        var (source, model, suggestions) = CommentaryWorkflow.ResolveOrigin(draftStore, request.DraftId, text, stored, courseId, user.Id.Value, aiClient.ModelName);
        var now = DateTime.UtcNow;
        var oldValue = existing is null ? null : $"Kaynak={existing.Source}";
        if (existing is null)
        {
            existing = new TermCommentary { Id = Guid.NewGuid(), CourseId = courseId, CreatedByUserId = user.Id, CreatedAt = now };
            dbContext.TermCommentaries.Add(existing);
        }
        existing.Text = text;
        existing.Source = source;
        existing.ModelName = model;
        existing.SuggestionsJson = CommentaryWorkflow.WriteSuggestions(suggestions);
        existing.ApprovedByUserId = user.Id;
        existing.ApprovedAt = now;
        await auditLog.WriteAsync(
            AuditActions.TermCommentarySaved,
            "Course",
            courseId,
            oldValue,
            $"Kaynak={source};Model={model ?? "-"};Uzunluk={text.Length}",
            null,
            cancellationToken,
            new AuditContext(CourseId: courseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(existing, cancellationToken);
    }

    private async Task<Course?> GetEditableCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking().SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        return await accessPolicy.CanEditCourseAsync(courseId, cancellationToken) ? course : null;
    }

    private async Task<TermFacts> BuildFactsAsync(Course course, TermAnalysisResponse term, CancellationToken cancellationToken)
    {
        var reader = new CourseReportReader(dbContext, new AnalysisService(dbContext, accessPolicy, policies), policies);
        var heading = await reader.ReadHeadingAsync(course.Id, cancellationToken);
        var readings = await reader.ReadCompletedExamsAsync(course.Id, cancellationToken);
        var outcomes = await reader.BuildOutcomesAsync(heading, readings, cancellationToken);
        var examOutcomes = readings
            .SelectMany(reading => reading.Overview.LearningOutcomes
                .Where(item => item.Shares.Count > 0 && !string.IsNullOrWhiteSpace(item.Code) && (item.RoundedSuccessRate ?? item.SuccessRate).HasValue)
                .Select(item => (Exam: SDS.Application.Imports.ExamTypeCodes.GetDisplayName(reading.ExamType), Rate: new AnalysisOutcomeRate(item.Code, (item.RoundedSuccessRate ?? item.SuccessRate)!.Value))))
            .ToList();
        var comparison = await termComparison.GetAsync(course.CatalogCourseId, cancellationToken);
        return TermCommentaryFactsBuilder.Build(term, outcomes, examOutcomes, comparison, course.Id);
    }

    private async Task<CommentaryResponse> ToResponseAsync(TermCommentary item, CancellationToken cancellationToken)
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
