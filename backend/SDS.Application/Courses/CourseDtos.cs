// Ders ve akademik yıl istek/yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.Courses;

public sealed record AcademicYearResponse(Guid Id, string Name, bool IsActive);

public class CreateCourseRequest
{
    [Required, StringLength(32)]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(160)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public Guid AcademicYearId { get; set; }

    public Guid? DepartmentId { get; set; }
}

public sealed class UpdateCourseRequest : CreateCourseRequest;
public sealed record CourseResponse(Guid Id, string Code, string Name, Guid AcademicYearId, string AcademicYear, int InstructorCount, int ExamCount, bool TermEvaluationAvailable, Guid DepartmentId, string Department, Guid TermId, string Term, TermSeason TermSeason, Guid CatalogCourseId, Guid? OutcomeSetVersionId);
public sealed record AssignInstructorRequest(Guid UserId);
public sealed record AddAssistantRequest(Guid UserId);
public sealed record AssistantCandidateResponse(Guid Id, string DisplayName, string Username, string? DepartmentName);
public sealed record CourseStaffResponse(Guid UserId, string DisplayName, string Username, CourseStaffKind Kind, DateTime CreatedAt);
