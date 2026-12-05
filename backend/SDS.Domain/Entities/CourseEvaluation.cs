// Dönemlik dersin ders değerlendirme metnini ve alınan önlemleri tanımlar.
namespace SDS.Domain.Entities;

public sealed class CourseEvaluation
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public string? Evaluation { get; set; }
    public string? Measures { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Course Course { get; set; } = null!;
}
