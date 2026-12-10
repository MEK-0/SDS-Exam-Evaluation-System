// Bologna içe aktarma önizleme, onay ve şablon endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Bologna;
using SDS.Application.Common;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.DepartmentHead)]
[Route("api/bologna")]
public sealed class BolognaController(IBolognaImportService importService) : ControllerBase
{
    private const long MaximumFileBytes = 5 * 1024 * 1024;

    [HttpPost("departments/{departmentId:guid}/preview/fetch")]
    [NotAuditedMutation("Yalnız önizleme ve Bologna kopyası kaydeder; ders ve öğrenme çıktısı değiştirmez.")]
    public async Task<ActionResult<ApiResponse<BolognaPreviewResponse>>> PreviewFromBologna(Guid departmentId, CancellationToken cancellationToken)
    {
        var response = await importService.PreviewFromBolognaAsync(departmentId, cancellationToken);
        return Ok(ApiResponse<BolognaPreviewResponse>.Ok(response));
    }

    [HttpPost("departments/{departmentId:guid}/preview/file")]
    [Consumes("multipart/form-data")]
    [NotAuditedMutation("Yalnız yüklenen dosyanın önizlemesini kaydeder; ders ve öğrenme çıktısı değiştirmez.")]
    public async Task<ActionResult<ApiResponse<BolognaPreviewResponse>>> PreviewFromFile(Guid departmentId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0) throw new ArgumentException("Yüklenecek dosya boş bırakılamaz.");
        if (file.Length > MaximumFileBytes) throw new ArgumentException("Dosya boyutu 5 MB sınırını aşamaz.");
        await using var stream = file.OpenReadStream();
        var response = await importService.PreviewFromFileAsync(departmentId, stream, file.FileName, cancellationToken);
        return Ok(ApiResponse<BolognaPreviewResponse>.Ok(response));
    }

    [HttpPost("departments/{departmentId:guid}/apply")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ApplyBolognaResponse>>> Apply(Guid departmentId, ApplyBolognaRequest request, CancellationToken cancellationToken)
    {
        var response = await importService.ApplyAsync(departmentId, request, cancellationToken);
        return Ok(ApiResponse<ApplyBolognaResponse>.Ok(response, "Seçilen değişiklikler uygulandı."));
    }

    [HttpGet("template")]
    public IActionResult Template()
    {
        return File(importService.CreateTemplate(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "bologna-sablonu.xlsx");
    }
}
