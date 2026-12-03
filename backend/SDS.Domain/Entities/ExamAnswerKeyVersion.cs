// Sınavın cevap anahtarının değişmez bir sürümünü (kaydedilen içerik özeti ve durumu) tanımlar.
namespace SDS.Domain.Entities;

public sealed class ExamAnswerKeyVersion
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public int VersionNo { get; set; }
    public AnswerKeyStatus Status { get; set; }
    public decimal MaximumScore { get; set; }
    public int QuestionCount { get; set; }
    public string? ContentJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Exam Exam { get; set; } = null!;
}
