// Ders değerlendirme raporunun bölüm başkanlığına gönderimini, geri çekilmesini, revizyon isteğini ve kabulünü sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.ReportSubmissions;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class ReportSubmissionsController(ICourseReportSubmissionService submissionService) : ControllerBase
{
    private const string NotFoundMessage = "Ders bulunamadı veya erişim yetkiniz yok.";

    [HttpGet("courses/{courseId:guid}/report-submission")]
    public async Task<ActionResult<ApiResponse<ReportSubmissionResponse>>> Get(Guid courseId, CancellationToken cancellationToken)
    {
        return ToResult(await submissionService.GetAsync(courseId, cancellationToken));
    }

    [HttpPost("courses/{courseId:guid}/report-submission/submit")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ReportSubmissionResponse>>> Submit(Guid courseId, CancellationToken cancellationToken)
    {
        return ToResult(await submissionService.SubmitAsync(courseId, cancellationToken));
    }

    [HttpPost("courses/{courseId:guid}/report-submission/withdraw")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ReportSubmissionResponse>>> Withdraw(Guid courseId, CancellationToken cancellationToken)
    {
        return ToResult(await submissionService.WithdrawAsync(courseId, cancellationToken));
    }

    [HttpPost("courses/{courseId:guid}/report-submission/request-revision")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ReportSubmissionResponse>>> RequestRevision(Guid courseId, RequestReportRevisionRequest request, CancellationToken cancellationToken)
    {
        return ToResult(await submissionService.RequestRevisionAsync(courseId, request, cancellationToken));
    }

    [HttpPost("courses/{courseId:guid}/report-submission/accept")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ReportSubmissionResponse>>> Accept(Guid courseId, CancellationToken cancellationToken)
    {
        return ToResult(await submissionService.AcceptAsync(courseId, cancellationToken));
    }

    [HttpGet("report-submissions/pending-count")]
    public async Task<ActionResult<ApiResponse<PendingReviewCountResponse>>> GetPendingCount(CancellationToken cancellationToken)
    {
        var count = await submissionService.GetPendingReviewCountAsync(cancellationToken);
        return Ok(ApiResponse<PendingReviewCountResponse>.Ok(new PendingReviewCountResponse(count)));
    }

    private ActionResult<ApiResponse<ReportSubmissionResponse>> ToResult(ReportSubmissionResponse? response)
    {
        return response is null
            ? NotFound(ApiResponse<ReportSubmissionResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<ReportSubmissionResponse>.Ok(response));
    }
}
