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
    public decimal? ProjectScore { get; set; }
    public decimal? HomeworkScore { get; set; }
    public decimal? PracticeScore { get; set; }
    public decimal? QuizScore { get; set; }
    public decimal ProjectWeight { get; set; }
    public decimal HomeworkWeight { get; set; }
    public decimal PracticeWeight { get; set; }
    public decimal QuizWeight { get; set; }
    public Guid? AssessmentPlanVersionId { get; set; }
    public bool? NeverAttended { get; set; }
    public Guid? GradingPolicyVersionId { get; set; }
    public decimal? PassThreshold { get; set; }
    public int MethodVersion { get; set; } = 1;
    public DateTime FinalizedAt { get; set; }
    public Course Course { get; set; } = null!;
}
