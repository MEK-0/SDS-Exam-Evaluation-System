// Bölüm başkanı ve dekan için bölümdeki derslerin dönem değerlendirme listesini ve toplu PDF indirmesini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Reports;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/management/departments/{departmentId:guid}/course-evaluations")]
public sealed class DepartmentEvaluationsController(IDepartmentEvaluationService evaluationService) : ControllerBase
{
    private const string NotFoundMessage = "Bölüm, dönem ya da ders bulunamadı veya erişim yetkiniz yok.";

    [HttpGet]
    public async Task<ActionResult<ApiResponse<DepartmentEvaluationResponse>>> Get(Guid departmentId, [FromQuery] Guid termId, CancellationToken cancellationToken)
    {
        var response = await evaluationService.GetAsync(departmentId, termId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<DepartmentEvaluationResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<DepartmentEvaluationResponse>.Ok(response));
    }

    [HttpGet("export.zip")]
    public async Task<IActionResult> ExportZip(Guid departmentId, [FromQuery] Guid termId, CancellationToken cancellationToken)
    {
        var file = await evaluationService.ExportZipAsync(departmentId, termId, cancellationToken);
        return file is null ? NotFound(ApiResponse<object>.Fail(NotFoundMessage)) : File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("{courseId:guid}/export.pdf")]
    public async Task<IActionResult> ExportCourse(Guid departmentId, Guid courseId, [FromQuery] Guid termId, CancellationToken cancellationToken)
    {
        var file = await evaluationService.ExportCoursePdfAsync(departmentId, termId, courseId, cancellationToken);
        return file is null ? NotFound(ApiResponse<object>.Fail(NotFoundMessage)) : File(file.Content, file.ContentType, file.FileName);
    }
}
