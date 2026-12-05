// Katalog dersinin dönem karşılaştırması ve rapor indirme endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Reports;
using SDS.Application.TermComparison;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/catalog/courses/{catalogCourseId:guid}/term-comparison")]
public sealed class TermComparisonController(ITermComparisonService termComparisonService) : ControllerBase
{
    private const string NotFoundMessage = "Katalog dersi bulunamadı veya erişim yetkiniz yok.";

    [HttpGet]
    public async Task<ActionResult<ApiResponse<TermComparisonResponse>>> Get(Guid catalogCourseId, CancellationToken cancellationToken)
    {
        var response = await termComparisonService.GetAsync(catalogCourseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TermComparisonResponse>.Fail(NotFoundMessage))
            : Ok(ApiResponse<TermComparisonResponse>.Ok(response));
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(Guid catalogCourseId, CancellationToken cancellationToken, [FromQuery] string? format = null)
    {
        var file = await termComparisonService.ExportAsync(catalogCourseId, ReportFormats.Parse(format), cancellationToken);
        return file is null
            ? NotFound(ApiResponse<object>.Fail(NotFoundMessage))
            : File(file.Content, file.ContentType, file.FileName);
    }
}
