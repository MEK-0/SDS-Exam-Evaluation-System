// Bir soru kâğıdı sürümü için son yapay zekâ ayrıştırma sonucunu yalnız onay karşılaştırması ve iz için saklar; değerlendirmede kullanılmaz.
namespace SDS.Domain.Entities;

public sealed class QuestionPaperAiParse
{
    public Guid Id { get; set; }
    public Guid QuestionPaperVersionId { get; set; }
    public string ResultJson { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public DateTime ParsedAt { get; set; }
    public Guid? ParsedByUserId { get; set; }
    public QuestionPaperVersion QuestionPaperVersion { get; set; } = null!;
}
