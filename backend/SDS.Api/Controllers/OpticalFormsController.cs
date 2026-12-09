// Boş optik form PDF'ini sınav bazlı ve genel olarak indirilebilir sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.OpticalForms;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class OpticalFormsController(IOpticalFormService opticalFormService) : ControllerBase
{
    [HttpGet("exams/{examId:guid}/optical-form")]
    public async Task<IActionResult> ForExam(Guid examId, CancellationToken cancellationToken, [FromQuery] int? questionCount = null, [FromQuery] bool booklet = false)
    {
        var file = await opticalFormService.GenerateForExamAsync(examId, questionCount, booklet, cancellationToken);
        return file is null
            ? NotFound(ApiResponse<object>.Fail("Sınav bulunamadı veya erişim yetkiniz yok."))
            : File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("optical-form/blank")]
    public IActionResult Blank([FromQuery] int? questionCount = null, [FromQuery] bool booklet = false)
    {
        var file = opticalFormService.GenerateBlank(questionCount, booklet);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
