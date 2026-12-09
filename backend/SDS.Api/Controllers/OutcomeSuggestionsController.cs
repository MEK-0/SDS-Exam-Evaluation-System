// Sınav soruları için yapay zekâ ÖÇ önerisi durumunu, öneri üretimini ve kabul bildirimini sunar; öneri kendiliğinden kaydedilmez.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.AiSuggestions;
using SDS.Application.Common;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/exams/{examId:guid}/outcome-suggestions")]
public sealed class OutcomeSuggestionsController(IOutcomeSuggestionService suggestionService) : ControllerBase
{
    private const string NotFoundMessage = "Sınav bulunamadı veya erişim yetkiniz yok.";

    [HttpGet("status")]
    public async Task<ActionResult<ApiResponse<OutcomeSuggestionStatusResponse>>> GetStatus(Guid examId, CancellationToken cancellationToken)
    {
        var response = await suggestionService.GetStatusAsync(examId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OutcomeSuggestionStatusResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<OutcomeSuggestionStatusResponse>.Ok(response));
    }

    [HttpPost]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<OutcomeSuggestionResponse>>> Suggest(Guid examId, CancellationToken cancellationToken)
    {
        var response = await suggestionService.SuggestAsync(examId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OutcomeSuggestionResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<OutcomeSuggestionResponse>.Ok(response));
    }

    [HttpPost("accepted")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> Accepted(Guid examId, AcceptedSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var recorded = await suggestionService.RecordAcceptedAsync(examId, request, cancellationToken);
        return recorded ? Ok(ApiResponse<object>.Ok(new { })) : NotFound(ApiResponse<object>.Fail(NotFoundMessage));
    }
}
