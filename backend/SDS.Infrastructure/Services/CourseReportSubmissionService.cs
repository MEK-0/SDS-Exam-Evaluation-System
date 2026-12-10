// Ders değerlendirme raporunun bölüm başkanlığına gönderim, geri çekme, revizyon ve kabul akışını yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Imports;
using SDS.Application.ReportSubmissions;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class CourseReportSubmissionService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog) : ICourseReportSubmissionService
{
    private const string TermClosedMessage = "Dönem kapalı ya da arşivlenmiş; rapor gönderim durumu değiştirilemez.";
    private const string TermReportName = "Dönem Değerlendirmesi";

    public async Task<ReportSubmissionResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        return await BuildResponseAsync(courseId, cancellationToken);
    }

    public async Task<ReportSubmissionResponse?> SubmitAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) throw new UnauthorizedAccessException("Raporu yalnız dersin sorumlusu gönderebilir.");
        await EnsureTermOpenAsync(courseId, cancellationToken);
        var submission = await FindOrCreateAsync(courseId, cancellationToken);
        if (submission.Status is not (ReportSubmissionStatus.Draft or ReportSubmissionStatus.RevisionRequested)) throw new InvalidOperationException("Rapor zaten gönderilmiş.");
        await EnsureTermEvaluationReadyAsync(courseId, cancellationToken);
        var previous = submission.Status;
        submission.SubmittedAt = DateTime.UtcNow;
        submission.SubmittedByUserId = currentUser.Get().Id;
        submission.RevisionNote = null;
        await TransitionAsync(submission, ReportSubmissionStatus.Submitted, AuditActions.ReportSubmitted, previous, null, cancellationToken);
        return await BuildResponseAsync(courseId, cancellationToken);
    }

    public async Task<ReportSubmissionResponse?> WithdrawAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) throw new UnauthorizedAccessException("Raporu yalnız dersin sorumlusu geri çekebilir.");
        await EnsureTermOpenAsync(courseId, cancellationToken);
        var submission = await FindOrCreateAsync(courseId, cancellationToken);
        if (submission.Status == ReportSubmissionStatus.Accepted) throw new InvalidOperationException("Kabul edilmiş rapor geri çekilemez; revizyon için bölüm başkanına başvurun.");
        if (submission.Status != ReportSubmissionStatus.Submitted) throw new InvalidOperationException("Yalnız gönderilmiş rapor geri çekilebilir.");
        submission.SubmittedAt = null;
        submission.SubmittedByUserId = null;
        await TransitionAsync(submission, ReportSubmissionStatus.Draft, AuditActions.ReportWithdrawn, submission.Status, null, cancellationToken);
        return await BuildResponseAsync(courseId, cancellationToken);
    }

    public async Task<ReportSubmissionResponse?> RequestRevisionAsync(Guid courseId, RequestReportRevisionRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken)) throw new UnauthorizedAccessException("Revizyonu yalnız dersin bölümünün başkanı isteyebilir.");
        var note = request.Note?.Trim();
        if (string.IsNullOrEmpty(note)) throw new ArgumentException("Revizyon için gerekçe girilmelidir.");
        await EnsureTermOpenAsync(courseId, cancellationToken);
        var submission = await FindOrCreateAsync(courseId, cancellationToken);
        var previous = submission.Status;
        if (previous is not (ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted)) throw new InvalidOperationException("Yalnız gönderilmiş ya da kabul edilmiş rapor için revizyon istenebilir.");
        var action = previous == ReportSubmissionStatus.Accepted ? AuditActions.ReportAcceptanceReopened : AuditActions.ReportRevisionRequested;
        submission.RevisionNote = note;
        await TransitionAsync(submission, ReportSubmissionStatus.RevisionRequested, action, previous, note, cancellationToken);
        return await BuildResponseAsync(courseId, cancellationToken);
    }

    public async Task<ReportSubmissionResponse?> AcceptAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken)) throw new UnauthorizedAccessException("Raporu yalnız dersin bölümünün başkanı kabul edebilir.");
        await EnsureTermOpenAsync(courseId, cancellationToken);
        var submission = await FindOrCreateAsync(courseId, cancellationToken);
        if (submission.Status != ReportSubmissionStatus.Submitted) throw new InvalidOperationException("Yalnız gönderilmiş rapor kabul edilebilir.");
        submission.RevisionNote = null;
        await TransitionAsync(submission, ReportSubmissionStatus.Accepted, AuditActions.ReportAccepted, submission.Status, null, cancellationToken);
        return await BuildResponseAsync(courseId, cancellationToken);
    }

    public async Task<int> GetPendingReviewCountAsync(CancellationToken cancellationToken)
    {
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var departments = scope.HeadDepartmentIds.ToList();
        if (departments.Count == 0) return 0;
        return await dbContext.CourseReportSubmissions.AsNoTracking()
            .CountAsync(item => item.Status == ReportSubmissionStatus.Submitted && departments.Contains(item.Course.DepartmentId), cancellationToken);
    }

    private async Task EnsureTermOpenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var status = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Term.Status).SingleAsync(cancellationToken);
        if (status != TermStatus.Open) throw new InvalidOperationException(TermClosedMessage);
    }

    private async Task EnsureTermEvaluationReadyAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Include(item => item.Department)
            .Include(item => item.Term)
            .Include(item => item.Exams)
            .SingleAsync(item => item.Id == courseId, cancellationToken);
        var policies = new GradingPolicyReader(dbContext);
        var evaluable = await new AssessmentPlanReader(dbContext, policies).GetEvaluableCourseIdsAsync([course], cancellationToken);
        if (evaluable.Contains(courseId)) return;
        var inspection = await new TermReportBuilder(dbContext, policies).InspectAsync(courseId, cancellationToken);
        var missing = inspection?.IncompleteComponents.Select(ExamTypeCodes.GetDisplayName).ToList() ?? [];
        var detail = missing.Count > 0 ? $"Eksik bileşenler: {string.Join(", ", missing)}." : "Tamamlanmış sınav bulunmuyor.";
        throw new InvalidOperationException($"Dönem değerlendirmesi henüz hazır değil; rapor gönderilemez. {detail}");
    }

    private async Task<CourseReportSubmission> FindOrCreateAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var existing = await dbContext.CourseReportSubmissions.SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        if (existing is not null) return existing;
        var created = new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = courseId, Status = ReportSubmissionStatus.Draft, UpdatedAt = DateTime.UtcNow };
        dbContext.CourseReportSubmissions.Add(created);
        return created;
    }

    private async Task TransitionAsync(CourseReportSubmission submission, ReportSubmissionStatus target, string action, ReportSubmissionStatus previous, string? note, CancellationToken cancellationToken)
    {
        var actorId = currentUser.Get().Id ?? throw new UnauthorizedAccessException();
        var now = DateTime.UtcNow;
        submission.Status = target;
        submission.UpdatedAt = now;
        dbContext.CourseReportTransitions.Add(new CourseReportTransition
        {
            Id = Guid.NewGuid(),
            CourseId = submission.CourseId,
            FromStatus = previous,
            ToStatus = target,
            ActorUserId = actorId,
            Note = note,
            CreatedAt = now
        });
        await auditLog.WriteAsync(action, AuditTargetTypes.Course, submission.CourseId, previous.ToString(), target.ToString(), note, cancellationToken, new AuditContext(CourseId: submission.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<ReportSubmissionResponse> BuildResponseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var submission = await dbContext.CourseReportSubmissions.AsNoTracking()
            .Include(item => item.SubmittedByUser)
            .SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        var status = submission?.Status ?? ReportSubmissionStatus.Draft;
        var termOpen = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Term.Status == TermStatus.Open).SingleAsync(cancellationToken);
        var responsible = await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken);
        var head = await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken);
        var history = await dbContext.CourseReportTransitions.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new ReportTransitionResponse(item.FromStatus, item.ToStatus, item.ActorUser.DisplayName, item.CreatedAt, item.Note))
            .ToListAsync(cancellationToken);
        var completed = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == courseId && item.Status == ExamStatus.Completed)
            .OrderBy(item => item.ExamType)
            .Select(item => item.ExamType)
            .ToListAsync(cancellationToken);
        var included = new List<string> { TermReportName };
        included.AddRange(completed.Select(type => $"{ExamTypeCodes.GetDisplayName(type)} sınav analizi"));
        return new ReportSubmissionResponse(
            courseId,
            status,
            submission?.SubmittedAt,
            submission?.SubmittedByUser?.DisplayName,
            status == ReportSubmissionStatus.RevisionRequested ? submission?.RevisionNote : null,
            termOpen && responsible && status is ReportSubmissionStatus.Draft or ReportSubmissionStatus.RevisionRequested,
            termOpen && responsible && status == ReportSubmissionStatus.Submitted,
            termOpen && head && status is ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted,
            included,
            history);
    }
}
