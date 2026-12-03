// Optik şablon listeleme, yönetim ve sınava şablon bağlama endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Exams;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class OpticalTemplatesController(IOpticalTemplateService templateService) : ControllerBase
{
    [HttpGet("optical-templates")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<OpticalTemplateResponse>>>> GetAll([FromQuery] Guid? courseId, CancellationToken cancellationToken)
    {
        var response = courseId.HasValue
            ? await templateService.GetForCourseAsync(courseId.Value, cancellationToken)
            : await templateService.GetAllAsync(cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyCollection<OpticalTemplateResponse>>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<IReadOnlyCollection<OpticalTemplateResponse>>.Ok(response));
    }

    [HttpPost("optical-templates")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<OpticalTemplateResponse>>> Create(SaveOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var response = await templateService.CreateAsync(request, cancellationToken);
        return Ok(ApiResponse<OpticalTemplateResponse>.Ok(response, "Optik şablon oluşturuldu."));
    }

    [HttpPut("optical-templates/{id:guid}")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<OpticalTemplateResponse>>> Update(Guid id, SaveOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var response = await templateService.UpdateAsync(id, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OpticalTemplateResponse>.Fail("Optik şablon bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<OpticalTemplateResponse>.Ok(response, "Optik şablonun yeni sürümü kaydedildi."));
    }

    [HttpPost("optical-templates/{id:guid}/default")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<OpticalTemplateResponse>>> SetDefault(Guid id, CancellationToken cancellationToken)
    {
        var response = await templateService.SetDefaultAsync(id, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OpticalTemplateResponse>.Fail("Optik şablon bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<OpticalTemplateResponse>.Ok(response, "Varsayılan optik şablon güncellendi."));
    }

    [HttpDelete("optical-templates/{id:guid}/default")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<OpticalTemplateResponse>>> ClearDefault(Guid id, CancellationToken cancellationToken)
    {
        var response = await templateService.ClearDefaultAsync(id, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OpticalTemplateResponse>.Fail("Optik şablon bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<OpticalTemplateResponse>.Ok(response, "Fakülteniz sistem varsayılanı şablonu kullanacak."));
    }

    [HttpGet("optical-templates/{id:guid}/versions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<OpticalTemplateVersionResponse>>>> GetVersions(Guid id, CancellationToken cancellationToken)
    {
        var response = await templateService.GetVersionsAsync(id, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyCollection<OpticalTemplateVersionResponse>>.Fail("Optik şablon bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<IReadOnlyCollection<OpticalTemplateVersionResponse>>.Ok(response));
    }

    [HttpPost("optical-templates/{id:guid}/copy")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.Dean)]
    public async Task<ActionResult<ApiResponse<OpticalTemplateResponse>>> Copy(Guid id, CopyOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var response = await templateService.CopyAsync(id, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<OpticalTemplateResponse>.Fail("Optik şablon bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<OpticalTemplateResponse>.Ok(response, "Optik şablon fakülteniz için kopyalandı."));
    }

    [HttpPut("exams/{examId:guid}/optical-template")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ExamResponse>>> BindToExam(Guid examId, BindExamTemplateRequest request, CancellationToken cancellationToken)
    {
        var response = await templateService.BindToExamAsync(examId, request.TemplateId!.Value, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<ExamResponse>.Fail("Sınav bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<ExamResponse>.Ok(response, "Optik şablon sınava bağlandı."));
    }
}
