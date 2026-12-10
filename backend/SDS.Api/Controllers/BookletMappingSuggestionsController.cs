// Kitapçık soru ve şık eşleme önerilerini üretme, onaylama ve reddetme uç noktalarını sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Security;
using SDS.Application.BookletMapping;
using SDS.Application.Common;
using SDS.Application.LearningOutcomes;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class BookletMappingSuggestionsController(IBookletMappingSuggestionService suggestionService) : ControllerBase
{
    private const string ExamNotFoundMessage = "Sınav bulunamadı veya erişim yetkiniz yok.";

    [HttpPost("exams/{examId:guid}/booklet-mapping-suggestions")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<LearningOutcomePageResponse>>> Suggest(Guid examId, CancellationToken cancellationToken)
    {
        var response = await suggestionService.SuggestAsync(examId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<LearningOutcomePageResponse>.Fail(ExamNotFoundMessage))
            : Ok(ApiResponse<LearningOutcomePageResponse>.Ok(response, "Eşleme önerisi yeniden üretildi. Kontrol edip onaylayın."));
    }

    [HttpPost("exams/{examId:guid}/booklet-mapping-suggestions/approve")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<LearningOutcomePageResponse>>> Approve(Guid examId, ApproveBookletSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var response = await suggestionService.ApproveAsync(examId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<LearningOutcomePageResponse>.Fail(ExamNotFoundMessage))
            : Ok(ApiResponse<LearningOutcomePageResponse>.Ok(response, "Eşlemeler onaylandı ve kaydedildi."));
    }

    [HttpPost("exams/{examId:guid}/booklet-mapping-suggestions/reject")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<LearningOutcomePageResponse>>> Reject(Guid examId, RejectBookletSuggestionsRequest request, CancellationToken cancellationToken)
    {
        var response = await suggestionService.RejectAsync(examId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<LearningOutcomePageResponse>.Fail(ExamNotFoundMessage))
            : Ok(ApiResponse<LearningOutcomePageResponse>.Ok(response, "Öneriler reddedildi."));
    }
}
