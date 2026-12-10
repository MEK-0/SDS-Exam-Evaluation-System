// Ders ve akademik yıl endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.AssessmentPlans;
using SDS.Application.Common;
using SDS.Application.Courses;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class CoursesController(ICourseService courseService) : ControllerBase
{
    [HttpGet("academic-years")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<AcademicYearResponse>>>> AcademicYears(CancellationToken cancellationToken) => Ok(ApiResponse<IReadOnlyCollection<AcademicYearResponse>>.Ok(await courseService.GetAcademicYearsAsync(cancellationToken)));

    [HttpGet("courses")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<CourseResponse>>>> GetCourses(CancellationToken cancellationToken) => Ok(ApiResponse<IReadOnlyCollection<CourseResponse>>.Ok(await courseService.GetCoursesAsync(cancellationToken)));

    [HttpPost("courses")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<CourseResponse>>> CreateCourse(CreateCourseRequest request, CancellationToken cancellationToken) => Ok(ApiResponse<CourseResponse>.Ok(await courseService.CreateCourseAsync(request, cancellationToken)));

    [HttpPost("courses/open-term")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<OpenTermCoursesResponse>>> OpenTermCourses(OpenTermCoursesRequest request, CancellationToken cancellationToken)
    {
        var response = await courseService.OpenTermCoursesAsync(request, cancellationToken);
        return Ok(ApiResponse<OpenTermCoursesResponse>.Ok(response, "Dönemin dersleri açıldı."));
    }

    [HttpGet("courses/{id:guid}")]
    public async Task<ActionResult<ApiResponse<CourseResponse>>> GetCourse(Guid id, CancellationToken cancellationToken)
    {
        var response = await courseService.GetCourseAsync(id, cancellationToken);
        return response is null ? NotFound(ApiResponse<CourseResponse>.Fail("Ders bulunamadı veya erişim yetkiniz yok.")) : Ok(ApiResponse<CourseResponse>.Ok(response));
    }

    [HttpPut("courses/{id:guid}")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<CourseResponse>>> UpdateCourse(Guid id, UpdateCourseRequest request, CancellationToken cancellationToken)
    {
        var response = await courseService.UpdateCourseAsync(id, request, cancellationToken);
        return response is null ? NotFound(ApiResponse<CourseResponse>.Fail("Ders bulunamadı.")) : Ok(ApiResponse<CourseResponse>.Ok(response));
    }

    [HttpPost("courses/{id:guid}/instructors")]
    [AuditedMutation]
    [Authorize(Roles = RoleNames.DepartmentHead)]
    public async Task<ActionResult<ApiResponse<object>>> AssignInstructor(Guid id, AssignInstructorRequest request, CancellationToken cancellationToken) => await courseService.AssignInstructorAsync(id, request, cancellationToken) ? Ok(ApiResponse<object>.Ok(new { }, "Eğitmen atandı.")) : NotFound(ApiResponse<object>.Fail("Ders veya eğitmen bulunamadı."));

    [HttpGet("courses/{courseId:guid}/staff")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<CourseStaffResponse>>>> GetStaff(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await courseService.GetStaffAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyCollection<CourseStaffResponse>>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<IReadOnlyCollection<CourseStaffResponse>>.Ok(response));
    }

    [HttpGet("courses/{courseId:guid}/assistant-candidates")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<AssistantCandidateResponse>>>> SearchAssistantCandidates(Guid courseId, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        var response = await courseService.SearchAssistantCandidatesAsync(courseId, search, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyCollection<AssistantCandidateResponse>>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<IReadOnlyCollection<AssistantCandidateResponse>>.Ok(response));
    }

    [HttpPost("courses/{courseId:guid}/assistants")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> AddAssistant(Guid courseId, AddAssistantRequest request, CancellationToken cancellationToken)
    {
        return await courseService.AddAssistantAsync(courseId, request, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Yardımcı atandı."))
            : NotFound(ApiResponse<object>.Fail("Ders veya kullanıcı bulunamadı veya erişim yetkiniz yok."));
    }

    [HttpDelete("courses/{courseId:guid}/assistants/{userId:guid}")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> RemoveAssistant(Guid courseId, Guid userId, CancellationToken cancellationToken)
    {
        return await courseService.RemoveAssistantAsync(courseId, userId, cancellationToken)
            ? Ok(ApiResponse<object>.Ok(new { }, "Yardımcı ataması kaldırıldı."))
            : NotFound(ApiResponse<object>.Fail("Yardımcı ataması bulunamadı veya erişim yetkiniz yok."));
    }

    [HttpGet("courses/{courseId:guid}/assessment-plan")]
    public async Task<ActionResult<ApiResponse<AssessmentPlanResponse>>> GetAssessmentPlan(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await courseService.GetAssessmentPlanAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<AssessmentPlanResponse>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<AssessmentPlanResponse>.Ok(response));
    }

    [HttpPut("courses/{courseId:guid}/assessment-plan")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<AssessmentPlanResponse>>> SaveAssessmentPlan(Guid courseId, SaveAssessmentPlanRequest request, CancellationToken cancellationToken)
    {
        var response = await courseService.SaveAssessmentPlanAsync(courseId, request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<AssessmentPlanResponse>.Fail("Ders bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<AssessmentPlanResponse>.Ok(response, "Değerlendirme planı kaydedildi."));
    }
}
