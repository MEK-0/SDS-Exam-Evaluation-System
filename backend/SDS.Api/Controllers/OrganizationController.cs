// Akademik yıl, dönem, bölüm ve yönetim rolü atama endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Organization;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/organization")]
public sealed class OrganizationController(IOrganizationService organizationService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<OrganizationResponse>>> Get(CancellationToken cancellationToken)
    {
        return Ok(ApiResponse<OrganizationResponse>.Ok(await organizationService.GetOrganizationAsync(cancellationToken)));
    }

    [HttpPost("academic-years")]
    [NotAuditedMutation("Takvim tanımı; not, sonuç veya yetki üretmez.")]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<AcademicYearNode>>> CreateAcademicYear(CreateAcademicYearRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.CreateAcademicYearAsync(request, cancellationToken);
        return Ok(ApiResponse<AcademicYearNode>.Ok(response, "Akademik yıl oluşturuldu."));
    }

    [HttpPost("terms")]
    [NotAuditedMutation("Takvim tanımı; not, sonuç veya yetki üretmez, dönem durumu değişikliği ayrıca denetlenir.")]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<TermNode>>> CreateTerm(CreateTermRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.CreateTermAsync(request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TermNode>.Fail("Akademik yıl bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<TermNode>.Ok(response, "Dönem oluşturuldu."));
    }

    [HttpGet("terms/{termId:guid}/close-preview")]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<TermClosePreviewResponse>>> GetClosePreview(Guid termId, CancellationToken cancellationToken)
    {
        var response = await organizationService.GetClosePreviewAsync(termId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TermClosePreviewResponse>.Fail("Dönem bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<TermClosePreviewResponse>.Ok(response));
    }

    [HttpPut("terms/{termId:guid}/status")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<TermNode>>> ChangeTermStatus(Guid termId, ChangeTermStatusRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.ChangeTermStatusAsync(termId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TermNode>.Fail("Dönem bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<TermNode>.Ok(response, "Dönem durumu güncellendi."));
    }

    [HttpPost("faculties/{facultyId:guid}/departments")]
    [NotAuditedMutation("Bölüm yapısı tanımı; yetki ataması ayrıca denetlenir.")]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<DepartmentNode>>> CreateDepartment(Guid facultyId, SaveDepartmentRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.CreateDepartmentAsync(facultyId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<DepartmentNode>.Fail("Fakülte bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<DepartmentNode>.Ok(response, "Bölüm oluşturuldu."));
    }

    [HttpPut("departments/{departmentId:guid}")]
    [NotAuditedMutation("Bölüm adı değişikliği; yetki ve not etkilemez.")]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<DepartmentNode>>> RenameDepartment(Guid departmentId, SaveDepartmentRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.RenameDepartmentAsync(departmentId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<DepartmentNode>.Fail("Bölüm bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<DepartmentNode>.Ok(response, "Bölüm adı güncellendi."));
    }

    [HttpPost("departments/{departmentId:guid}/heads")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<RoleAssignmentResponse>>> AssignDepartmentHead(Guid departmentId, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.AssignDepartmentHeadAsync(departmentId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<RoleAssignmentResponse>.Fail("Bölüm veya kullanıcı bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<RoleAssignmentResponse>.Ok(response, "Bölüm başkanı atandı."));
    }

    [HttpDelete("departments/{departmentId:guid}/heads/{userId:guid}")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<object>>> RemoveDepartmentHead(Guid departmentId, Guid userId, CancellationToken cancellationToken)
    {
        return await organizationService.RemoveDepartmentHeadAsync(departmentId, userId, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Bölüm başkanı kaldırıldı."))
            : NotFound(ApiResponse<object>.Fail("Bölüm başkanı ataması bulunamadı veya erişim yetkiniz yok."));
    }

    [HttpPost("faculties/{facultyId:guid}/deans")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<RoleAssignmentResponse>>> GrantDean(Guid facultyId, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var response = await organizationService.GrantDeanAsync(facultyId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<RoleAssignmentResponse>.Fail("Fakülte veya kullanıcı bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<RoleAssignmentResponse>.Ok(response, "Dekanlık yetkisi verildi."));
    }

    [HttpDelete("faculties/{facultyId:guid}/deans/{userId:guid}")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<object>>> RevokeDean(Guid facultyId, Guid userId, CancellationToken cancellationToken)
    {
        return await organizationService.RevokeDeanAsync(facultyId, userId, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Dekanlık yetkisi kaldırıldı."))
            : NotFound(ApiResponse<object>.Fail("Dekanlık ataması bulunamadı veya erişim yetkiniz yok."));
    }
}
