// Sınav değerlendirme ve iyileştirme önerileri metninin durumunu, yapay zekâ taslağını ve onaylı kaydı sunar; taslak kendiliğinden kaydedilmez.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.ExamCommentary;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/exams/{examId:guid}/commentary")]
public sealed class ExamCommentaryController(IExamCommentaryService commentaryService) : ControllerBase
{
    private const string NotFoundMessage = "Sınav bulunamadı veya erişim yetkiniz yok.";

    [HttpGet]
    public async Task<ActionResult<ApiResponse<ExamCommentaryStateResponse>>> Get(Guid examId, CancellationToken cancellationToken)
    {
        var response = await commentaryService.GetAsync(examId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<ExamCommentaryStateResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<ExamCommentaryStateResponse>.Ok(response));
    }

    [HttpPost("draft")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CommentaryDraftResponse>>> Draft(Guid examId, CancellationToken cancellationToken)
    {
        var response = await commentaryService.DraftAsync(examId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CommentaryDraftResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<CommentaryDraftResponse>.Ok(response));
    }

    [HttpPut]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ExamCommentaryResponse>>> Save(Guid examId, SaveCommentaryRequest request, CancellationToken cancellationToken)
    {
        var response = await commentaryService.SaveAsync(examId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<ExamCommentaryResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<ExamCommentaryResponse>.Ok(response));
    }
}
