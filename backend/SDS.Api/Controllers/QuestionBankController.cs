// Soru bankasının süzmeli ve sayfalı listeleme endpointini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.QuestionBank;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/question-bank")]
public sealed class QuestionBankController(IQuestionBankService questionBankService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<QuestionBankResponse>>> Get([FromQuery] QuestionBankQuery query, CancellationToken cancellationToken)
    {
        var response = await questionBankService.GetAsync(query, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<QuestionBankResponse>.Fail("Katalog dersi bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<QuestionBankResponse>.Ok(response));
    }
}
