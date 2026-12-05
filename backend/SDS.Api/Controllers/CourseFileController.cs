// Ders değerlendirme metinleri ve MÜDEK ders dosyası endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Reports;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/courses/{courseId:guid}")]
public sealed class CourseFileController(ICourseFileService courseFileService) : ControllerBase
{
    private const string NotFoundMessage = "Ders bulunamadı veya erişim yetkiniz yok.";

    [HttpGet("evaluation")]
    public async Task<ActionResult<ApiResponse<CourseEvaluationResponse>>> GetEvaluation(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await courseFileService.GetEvaluationAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CourseEvaluationResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<CourseEvaluationResponse>.Ok(response));
    }

    [HttpPut("evaluation")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CourseEvaluationResponse>>> SaveEvaluation(Guid courseId, SaveCourseEvaluationRequest request, CancellationToken cancellationToken)
    {
        var response = await courseFileService.SaveEvaluationAsync(courseId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CourseEvaluationResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<CourseEvaluationResponse>.Ok(response, "Ders değerlendirmesi kaydedildi."));
    }

    [HttpGet("course-file/export")]
    public async Task<IActionResult> Export(
        Guid courseId,
        CancellationToken cancellationToken,
        [FromQuery] string? format = null,
        [FromQuery] bool anonymous = true)
    {
        var file = await courseFileService.ExportAsync(courseId, ReportFormats.Parse(format), anonymous, cancellationToken);
        return file is null
            ? NotFound(ApiResponse<object>.Fail(NotFoundMessage))
            : File(file.Content, file.ContentType, file.FileName);
    }
}
