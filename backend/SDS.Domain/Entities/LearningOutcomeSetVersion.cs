// Katalog dersinin değişmez öğrenme çıktısı seti sürümünü temsil eder.
namespace SDS.Domain.Entities;

public sealed class LearningOutcomeSetVersion
{
    public Guid Id { get; set; }
    public Guid CatalogCourseId { get; set; }
    public int VersionNo { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public LearningOutcomeSource Source { get; set; }
    public CatalogCourse CatalogCourse { get; set; } = null!;
    public User? CreatedByUser { get; set; }
    public ICollection<LearningOutcome> Outcomes { get; set; } = new List<LearningOutcome>();
}

public enum LearningOutcomeSource
{
    Migration,
    Manual,
    Json,
    Excel,
    Live,
    Snapshot
}
