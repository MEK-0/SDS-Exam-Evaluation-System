// Ders ve akademik yıl istek/yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.Courses;

public sealed record AcademicYearResponse(Guid Id, string Name, bool IsActive);

public sealed class CreateCourseRequest
{
    [Required]
    public Guid CatalogCourseId { get; set; }

    [Required]
    public Guid TermId { get; set; }

    public Guid? ResponsibleUserId { get; set; }
}

public sealed class UpdateCourseRequest
{
    [Required, StringLength(32)]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(160)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public Guid AcademicYearId { get; set; }

    public Guid? DepartmentId { get; set; }
}

public sealed class OpenTermCoursesRequest
{
    [Required]
    public Guid DepartmentId { get; set; }

    [Required]
    public Guid TermId { get; set; }
}

public sealed record CourseWithoutResponsible(Guid CourseId, string Code, string Name, string? CoordinatorName);
public sealed record OpenTermCoursesResponse(int CandidateCount, int OpenedCount, int SkippedCount, IReadOnlyCollection<CourseWithoutResponsible> WithoutResponsible);
public sealed record CourseResponse(Guid Id, string Code, string Name, Guid AcademicYearId, string AcademicYear, int InstructorCount, int ExamCount, bool TermEvaluationAvailable, Guid DepartmentId, string Department, Guid TermId, string Term, TermSeason TermSeason, Guid CatalogCourseId, Guid? OutcomeSetVersionId, bool CanEdit = false, bool CanManageStaff = false, bool CanManageResponsibles = false, ReportSubmissionStatus ReportStatus = ReportSubmissionStatus.Draft, bool CanSubmitReport = false, bool CanWithdrawReport = false, string? ReportRevisionNote = null, DateTime? ReportSubmittedAt = null, bool ReportLocked = false);
public sealed record AssignInstructorRequest(Guid UserId);
public sealed record AddAssistantRequest(Guid UserId);
public sealed record AssistantCandidateResponse(Guid Id, string DisplayName, string Username, string? DepartmentName);
public sealed record CourseStaffResponse(Guid UserId, string DisplayName, string Username, CourseStaffKind Kind, DateTime CreatedAt);
