// Akademik yıl içindeki güz/bahar dönemini tanımlar.
namespace SDS.Domain.Entities;

public sealed class Term
{
    public Guid Id { get; set; }
    public Guid AcademicYearId { get; set; }
    public TermSeason Season { get; set; }
    public TermStatus Status { get; set; } = TermStatus.Open;
    public AcademicYear AcademicYear { get; set; } = null!;
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}

public enum TermSeason
{
    Fall,
    Spring
}

public enum TermStatus
{
    Open,
    Closed,
    Archived
}
