// Sistem Yöneticisinin hesap, dekan ataması ve salt okunur teknik ayar endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Admin;
using SDS.Application.Common;
using SDS.Application.Security;
using SDS.Application.SystemAdministration;

namespace SDS.Api.Controllers;

[ApiController]
[AllowSystemAdmin]
[Authorize(Roles = RoleNames.SystemAdmin)]
[Route("api/system")]
public sealed class SystemController(ISystemAdminService systemService) : ControllerBase
{
    [HttpGet("users")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<SystemUserResponse>>>> Users(CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<IReadOnlyCollection<SystemUserResponse>>.Ok(await systemService.GetUsersAsync(cancellationToken)));
    }

    [HttpGet("organization")]
    public async Task<ActionResult<ApiResponse<SystemOrganizationResponse>>> Organization(CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<SystemOrganizationResponse>.Ok(await systemService.GetOrganizationAsync(cancellationToken)));
    }

    [HttpPost("users")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CreateManagedUserResponse>>> CreateAccount(CreateSystemAccountRequest request, CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<CreateManagedUserResponse>.Ok(await systemService.CreateAccountAsync(request, cancellationToken)));
    }

    [HttpPost("users/{id:guid}/reset-password")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CreateManagedUserResponse>>> ResetPassword(Guid id, CancellationToken cancellationToken)
    {
        var response = await systemService.ResetPasswordAsync(id, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CreateManagedUserResponse>.Fail("Kullanıcı bulunamadı."))
            : Ok(ApiResponse<CreateManagedUserResponse>.Ok(response, "Geçici şifre oluşturuldu."));
    }

    [HttpPost("deans")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> AssignDean(AssignDeanRequest request, CancellationToken cancellationToken)
    {
        return await systemService.AssignDeanAsync(request, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Dekan atandı."))
            : NotFound(ApiResponse<object>.Fail("Kullanıcı veya fakülte bulunamadı."));
    }

    [HttpDelete("deans/{userId:guid}/faculties/{facultyId:guid}")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> RemoveDean(Guid userId, Guid facultyId, CancellationToken cancellationToken)
    {
        return await systemService.RemoveDeanAsync(userId, facultyId, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Dekanlık kaldırıldı."))
            : NotFound(ApiResponse<object>.Fail("Dekan ataması bulunamadı."));
    }

    [HttpPost("users/{id:guid}/system-admin")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> GrantSystemAdmin(Guid id, CancellationToken cancellationToken)
    {
        return await systemService.GrantSystemAdminAsync(id, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Sistem Yöneticisi yetkisi verildi."))
            : NotFound(ApiResponse<object>.Fail("Kullanıcı bulunamadı."));
    }

    [HttpGet("settings")]
    public async Task<ActionResult<ApiResponse<TechnicalSettingsResponse>>> Settings(CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<TechnicalSettingsResponse>.Ok(await systemService.GetTechnicalSettingsAsync(cancellationToken)));
    }

    [HttpPost("settings/ai-test")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<AiConnectionTestResponse>>> TestAi(CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<AiConnectionTestResponse>.Ok(await systemService.TestAiConnectionAsync(cancellationToken)));
    }
}
