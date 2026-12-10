// Fakülte, bölüm, akademik yıl, dönem ve yönetim rolü yönetimi için istek ve yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.Common;
using SDS.Domain.Entities;

namespace SDS.Application.Organization;

public sealed class CreateAcademicYearRequest
{
    [Required, StringLength(32)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public sealed class CreateTermRequest
{
    [Required] public Guid AcademicYearId { get; set; }
    [Required] public TermSeason Season { get; set; }
}

public sealed class ChangeTermStatusRequest
{
    [Required] public TermStatus Status { get; set; }
    public bool ConfirmIncomplete { get; set; }
}

public sealed class SaveDepartmentRequest
{
    [Required, StringLength(160, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
}

public sealed class AssignRoleRequest
{
    [Required] public Guid UserId { get; set; }
}

public sealed record TermNode(Guid Id, Guid AcademicYearId, string AcademicYear, TermSeason Season, TermStatus Status);
public sealed record AcademicYearNode(Guid Id, string Name, bool IsActive, IReadOnlyCollection<TermNode> Terms);
public sealed record OrganizationUserRef(Guid UserId, string DisplayName);
public sealed record DepartmentNode(Guid Id, Guid FacultyId, string Name, IReadOnlyCollection<OrganizationUserRef> Heads);
public sealed record FacultyNode(Guid Id, string Name, IReadOnlyCollection<OrganizationUserRef> Deans, IReadOnlyCollection<DepartmentNode> Departments, IReadOnlyCollection<AcademicYearNode> AcademicYears);
public sealed record OrganizationResponse(IReadOnlyCollection<FacultyNode> Faculties);
public sealed record RoleAssignmentResponse(Guid Id, Guid UserId, string DisplayName, ManagementRole Role, Guid? FacultyId, Guid? DepartmentId);

public sealed record IncompleteCourseResponse(Guid CourseId, string Code, string Name, string DepartmentName, IReadOnlyCollection<ExamType> MissingComponents, IReadOnlyCollection<string> MissingComponentNames, int StudentCount);
public sealed record UnsubmittedCourseResponse(Guid CourseId, string Code, string Name, string DepartmentName, ReportSubmissionStatus ReportStatus);
public sealed record TermClosePreviewResponse(Guid TermId, IReadOnlyCollection<IncompleteCourseResponse> IncompleteCourses, IReadOnlyCollection<UnsubmittedCourseResponse>? UnsubmittedCourses = null);

public sealed class TermCloseConfirmationRequiredException(TermClosePreviewResponse details)
    : ConfirmationRequiredException($"{details.IncompleteCourses.Count} dersin değerlendirme bileşenleri eksik. Bu dersler eksik veri durumuyla sabitlenecek. Devam etmek için onay verin; onay verilmeden hiçbir değişiklik yapılmadı.", details)
{
    public TermClosePreviewResponse Details { get; } = details;
}
