// Bir öğrenme çıktısı seti sürümündeki değişmez çıktıyı tanımlar.
namespace SDS.Domain.Entities;

public sealed class LearningOutcome
{
    public Guid Id { get; set; }
    public Guid SetVersionId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public LearningOutcomeSetVersion SetVersion { get; set; } = null!;
    public ICollection<QuestionLearningOutcome> QuestionLinks { get; set; } = new List<QuestionLearningOutcome>();
}
