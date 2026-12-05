// Bölüm ve fakülte dönem raporu endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Reports;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public sealed class ManagementReportsController(IManagementReportService reportService) : ControllerBase
{
    private const string DepartmentNotFoundMessage = "Bölüm ya da dönem bulunamadı veya erişim yetkiniz yok.";
    private const string FacultyNotFoundMessage = "Fakülte ya da dönem bulunamadı veya erişim yetkiniz yok.";

    [HttpGet("departments/{departmentId:guid}")]
    public async Task<ActionResult<ApiResponse<DepartmentReportResponse>>> GetDepartment(Guid departmentId, [FromQuery] Guid termId, CancellationToken cancellationToken)
    {
        var response = await reportService.GetDepartmentAsync(departmentId, termId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<DepartmentReportResponse>.Fail(DepartmentNotFoundMessage))
            : Ok(ApiResponse<DepartmentReportResponse>.Ok(response));
    }

    [HttpGet("departments/{departmentId:guid}/export")]
    public async Task<IActionResult> ExportDepartment(Guid departmentId, [FromQuery] Guid termId, CancellationToken cancellationToken, [FromQuery] string? format = null)
    {
        var file = await reportService.ExportDepartmentAsync(departmentId, termId, ReportFormats.Parse(format), cancellationToken);
        return file is null
            ? NotFound(ApiResponse<object>.Fail(DepartmentNotFoundMessage))
            : File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("faculties/{facultyId:guid}")]
    public async Task<ActionResult<ApiResponse<FacultyReportResponse>>> GetFaculty(Guid facultyId, [FromQuery] Guid termId, CancellationToken cancellationToken)
    {
        var response = await reportService.GetFacultyAsync(facultyId, termId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<FacultyReportResponse>.Fail(FacultyNotFoundMessage))
            : Ok(ApiResponse<FacultyReportResponse>.Ok(response));
    }

    [HttpGet("faculties/{facultyId:guid}/export")]
    public async Task<IActionResult> ExportFaculty(Guid facultyId, [FromQuery] Guid termId, CancellationToken cancellationToken, [FromQuery] string? format = null)
    {
        var file = await reportService.ExportFacultyAsync(facultyId, termId, ReportFormats.Parse(format), cancellationToken);
        return file is null
            ? NotFound(ApiResponse<object>.Fail(FacultyNotFoundMessage))
            : File(file.Content, file.ContentType, file.FileName);
    }
}
