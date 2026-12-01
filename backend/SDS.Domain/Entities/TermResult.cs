// Dönem Kapalı/Arşiv olduğunda sabitlenen öğrenci dönem sonucunu ve kullanılan not kuralı sürümünü tanımlar.
namespace SDS.Domain.Entities;

public sealed class TermResult
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Guid TermId { get; set; }
    public string StudentNumber { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public decimal? MidtermScore { get; set; }
    public decimal? FinalScore { get; set; }
    public decimal? MakeUpScore { get; set; }
    public decimal? EffectiveExamScore { get; set; }
    public decimal? WeightedScore { get; set; }
    public string? LetterGrade { get; set; }
    public decimal MidtermWeight { get; set; }
    public decimal FinalWeight { get; set; }
    public Guid? GradingPolicyVersionId { get; set; }
    public DateTime FinalizedAt { get; set; }
    public Course Course { get; set; } = null!;
}
