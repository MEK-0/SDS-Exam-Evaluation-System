// Dönem değerlendirme ve iyileştirme önerileri metninin durumunu, yapay zekâ taslağını ve onaylı kaydı sunar; taslak kendiliğinden kaydedilmez.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.ExamCommentary;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/courses/{courseId:guid}/term-commentary")]
public sealed class TermCommentaryController(ITermCommentaryService commentaryService) : ControllerBase
{
    private const string NotFoundMessage = "Ders bulunamadı veya erişim yetkiniz yok.";

    [HttpGet]
    public async Task<ActionResult<ApiResponse<TermCommentaryStateResponse>>> Get(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await commentaryService.GetAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TermCommentaryStateResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<TermCommentaryStateResponse>.Ok(response));
    }

    [HttpPost("draft")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CommentaryDraftResponse>>> Draft(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await commentaryService.DraftAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CommentaryDraftResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<CommentaryDraftResponse>.Ok(response));
    }

    [HttpPut]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CommentaryResponse>>> Save(Guid courseId, SaveCommentaryRequest request, CancellationToken cancellationToken)
    {
        var response = await commentaryService.SaveAsync(courseId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CommentaryResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<CommentaryResponse>.Ok(response));
    }
}
