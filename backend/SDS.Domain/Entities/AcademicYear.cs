// SDS akademik yıl varlığını tanımlar.
namespace SDS.Domain.Entities;

public sealed class AcademicYear
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public ICollection<Term> Terms { get; set; } = new List<Term>();
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}
