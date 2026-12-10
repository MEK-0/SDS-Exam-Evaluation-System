// Öğrenci, ders öğrenme çıktısı ve örnek kâğıt raporu endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Reports;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class CourseReportsController(ICourseReportService reportService) : ControllerBase
{
    private const string CourseNotFoundMessage = "Ders bulunamadı veya erişim yetkiniz yok.";
    private const string StudentNotFoundMessage = "Ders ya da öğrenci bulunamadı veya erişim yetkiniz yok.";
    private const string ExamNotFoundMessage = "Sınav bulunamadı veya erişim yetkiniz yok.";

    [HttpGet("courses/{courseId:guid}/reports/students")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ReportStudentOption>>>> GetStudents(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await reportService.GetStudentsAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<IReadOnlyList<ReportStudentOption>>.Fail(CourseNotFoundMessage))
            : Ok(ApiResponse<IReadOnlyList<ReportStudentOption>>.Ok(response));
    }

    [HttpGet("courses/{courseId:guid}/reports/student")]
    public async Task<ActionResult<ApiResponse<StudentReportResponse>>> GetStudent(Guid courseId, [FromQuery] string studentNumber, CancellationToken cancellationToken)
    {
        var response = await reportService.GetStudentAsync(courseId, studentNumber, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<StudentReportResponse>.Fail(StudentNotFoundMessage))
            : Ok(ApiResponse<StudentReportResponse>.Ok(response));
    }

    [HttpGet("courses/{courseId:guid}/reports/student/export")]
    public async Task<IActionResult> ExportStudent(
        Guid courseId,
        [FromQuery] string studentNumber,
        CancellationToken cancellationToken,
        [FromQuery] string? format = null,
        [FromQuery] bool anonymous = false)
    {
        var file = await reportService.ExportStudentAsync(courseId, studentNumber, ReportFormats.Parse(format), anonymous, cancellationToken);
        return ToResult(file, StudentNotFoundMessage);
    }

    [HttpGet("courses/{courseId:guid}/reports/outcomes")]
    public async Task<ActionResult<ApiResponse<CourseOutcomeReportResponse>>> GetOutcomes(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await reportService.GetOutcomesAsync(courseId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<CourseOutcomeReportResponse>.Fail(CourseNotFoundMessage))
            : Ok(ApiResponse<CourseOutcomeReportResponse>.Ok(response));
    }

    [HttpGet("courses/{courseId:guid}/reports/outcomes/export")]
    public async Task<IActionResult> ExportOutcomes(Guid courseId, CancellationToken cancellationToken, [FromQuery] string? format = null)
    {
        var file = await reportService.ExportOutcomesAsync(courseId, ReportFormats.Parse(format), cancellationToken);
        return ToResult(file, CourseNotFoundMessage);
    }

    [HttpGet("exams/{examId:guid}/reports/sample-papers")]
    public async Task<ActionResult<ApiResponse<SamplePapersResponse>>> GetSamplePapers(Guid examId, CancellationToken cancellationToken, [FromQuery] string? perGroup = null)
    {
        var response = await reportService.GetSamplePapersAsync(examId, SamplePaperSelector.ParsePerGroup(perGroup), cancellationToken);
        return response is null
            ? NotFound(ApiResponse<SamplePapersResponse>.Fail(ExamNotFoundMessage))
            : Ok(ApiResponse<SamplePapersResponse>.Ok(response));
    }

    [HttpGet("exams/{examId:guid}/reports/sample-papers/export")]
    public async Task<IActionResult> ExportSamplePapers(
        Guid examId,
        CancellationToken cancellationToken,
        [FromQuery] string? format = null,
        [FromQuery] bool anonymous = true,
        [FromQuery] string? perGroup = null)
    {
        var file = await reportService.ExportSamplePapersAsync(examId, ReportFormats.Parse(format), anonymous, SamplePaperSelector.ParsePerGroup(perGroup), cancellationToken);
        return ToResult(file, ExamNotFoundMessage);
    }

    [HttpGet("exams/{examId:guid}/reports/sample-papers/optical-export")]
    public async Task<IActionResult> ExportSampleOpticalForms(Guid examId, CancellationToken cancellationToken, [FromQuery] bool anonymous = true, [FromQuery] string? perGroup = null)
    {
        var file = await reportService.ExportSampleOpticalFormsAsync(examId, anonymous, SamplePaperSelector.ParsePerGroup(perGroup), cancellationToken);
        return ToResult(file, ExamNotFoundMessage);
    }

    private IActionResult ToResult(ReportFile? file, string notFoundMessage)
    {
        return file is null
            ? NotFound(ApiResponse<object>.Fail(notFoundMessage))
            : File(file.Content, file.ContentType, file.FileName);
    }
}
