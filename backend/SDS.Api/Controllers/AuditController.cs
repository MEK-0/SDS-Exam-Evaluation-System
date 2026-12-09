// Dekanlık ve bölüm başkanı için denetim kaydını salt okunur listeler ve üç işlem türünü geri alır.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Audit;
using SDS.Application.Common;
using SDS.Application.Reports;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.Management)]
[Route("api/admin/audit-entries")]
public sealed class AuditController(IAuditQueryService auditQueryService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AuditEntryPageResponse>>> List([FromQuery] AuditEntryQuery query, CancellationToken cancellationToken)
    {
        var response = await auditQueryService.GetAsync(query, cancellationToken);
        return Ok(ApiResponse<AuditEntryPageResponse>.Ok(response));
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] AuditEntryQuery query, CancellationToken cancellationToken, [FromQuery] string? format = null)
    {
        var file = await auditQueryService.ExportAsync(query, ReportFormats.Parse(format), cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost("{id:guid}/undo")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<AuditEntryResponse>>> Undo(Guid id, UndoAuditEntryRequest request, CancellationToken cancellationToken)
    {
        var response = await auditQueryService.UndoAsync(id, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<AuditEntryResponse>.Fail("Denetim kaydı bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<AuditEntryResponse>.Ok(response, "İşlem geri alındı."));
    }
}
