// Kullanıcının bir soru kâğıdı sürümü için düzeltip onayladığı soruların değişmez kaydını tanımlar.
namespace SDS.Domain.Entities;

public sealed class QuestionPaperApproval
{
    public Guid Id { get; set; }
    public Guid QuestionPaperVersionId { get; set; }
    public string QuestionsJson { get; set; } = string.Empty;
    public DateTime ApprovedAt { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public QuestionPaperParseSource Source { get; set; } = QuestionPaperParseSource.Rule;
    public string? AiModel { get; set; }
    public QuestionPaperVersion QuestionPaperVersion { get; set; } = null!;
}

public enum QuestionPaperParseSource
{
    Rule,
    Ai,
    ManuallyEdited
}
