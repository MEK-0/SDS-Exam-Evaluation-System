// SDS bölüm varlığını tanımlar.
namespace SDS.Domain.Entities;

public sealed class Department
{
    public Guid Id { get; set; }
    public Guid FacultyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Faculty Faculty { get; set; } = null!;
    public ICollection<Course> Courses { get; set; } = new List<Course>();
}
