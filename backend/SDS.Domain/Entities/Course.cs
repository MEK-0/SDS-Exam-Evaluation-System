// SDS ders varlığını tanımlar.
namespace SDS.Domain.Entities;

public sealed class Course
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid AcademicYearId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid TermId { get; set; }
    public Guid CatalogCourseId { get; set; }
    public Guid? OutcomeSetVersionId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public Department Department { get; set; } = null!;
    public Term Term { get; set; } = null!;
    public CatalogCourse CatalogCourse { get; set; } = null!;
    public LearningOutcomeSetVersion? OutcomeSetVersion { get; set; }
    public ICollection<CourseStaff> Staff { get; set; } = new List<CourseStaff>();
    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
}
