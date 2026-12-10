// Katalog dersi ve dönemlik dersin öğrenme çıktısı sürümü endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Catalog;
using SDS.Application.Common;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class CatalogController(ICatalogService catalogService) : ControllerBase
{
    [HttpGet("catalog/departments/{departmentId:guid}/courses")]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<CatalogCourseResponse>>>> GetDepartmentCourses(Guid departmentId, CancellationToken cancellationToken)
    {
        var response = await catalogService.GetDepartmentCoursesAsync(departmentId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyCollection<CatalogCourseResponse>>.Fail("Bölüm bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<IReadOnlyCollection<CatalogCourseResponse>>.Ok(response));
    }

    [HttpGet("catalog/courses/{catalogCourseId:guid}")]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<CatalogCourseDetailResponse>>> GetCatalogCourse(Guid catalogCourseId, CancellationToken cancellationToken)
    {
        var response = await catalogService.GetCourseAsync(catalogCourseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CatalogCourseDetailResponse>.Fail("Katalog dersi bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<CatalogCourseDetailResponse>.Ok(response));
    }

    [HttpGet("courses/{courseId:guid}/outcome-set")]
    public async Task<ActionResult<ApiResponse<CourseOutcomeSetResponse>>> GetOutcomeSet(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await catalogService.GetOutcomeSetAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CourseOutcomeSetResponse>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<CourseOutcomeSetResponse>.Ok(response));
    }

    [HttpPut("courses/{courseId:guid}/outcome-set")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<ChangeOutcomeSetResponse>>> ChangeOutcomeSet(Guid courseId, ChangeOutcomeSetRequest request, CancellationToken cancellationToken)
    {
        var response = await catalogService.ChangeOutcomeSetAsync(courseId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<ChangeOutcomeSetResponse>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<ChangeOutcomeSetResponse>.Ok(response, "Öğrenme çıktısı sürümü güncellendi."));
    }
}
