// Dönemden bağımsız katalog dersi tanımını temsil eder.
namespace SDS.Domain.Entities;

public sealed class CatalogCourse
{
    public Guid Id { get; set; }
    public Guid DepartmentId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? Semester { get; set; }
    public TermSeason? Season { get; set; }
    public decimal? Ects { get; set; }
    public decimal? Credit { get; set; }
    public CatalogCourseType? Type { get; set; }
    public Guid? CoordinatorUserId { get; set; }
    public string? CoordinatorUsername { get; set; }
    public string? CoordinatorName { get; set; }
    public string? BolognaDetailId { get; set; }
    public string? ProgramId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Department Department { get; set; } = null!;
    public User? CoordinatorUser { get; set; }
    public ICollection<LearningOutcomeSetVersion> OutcomeSetVersions { get; set; } = new List<LearningOutcomeSetVersion>();
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}

public enum CatalogCourseType
{
    Compulsory,
    Elective
}
