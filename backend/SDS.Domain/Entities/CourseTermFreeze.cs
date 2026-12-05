// Dersin dönem kapanışında sabitlenen değerlendirme kurallarını ve yöntem sürümünü tanımlar.
namespace SDS.Domain.Entities;

public sealed class CourseTermFreeze
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Guid TermId { get; set; }
    public decimal MidtermWeight { get; set; }
    public decimal FinalWeight { get; set; }
    public decimal ProjectWeight { get; set; }
    public decimal HomeworkWeight { get; set; }
    public decimal PracticeWeight { get; set; }
    public decimal QuizWeight { get; set; }
    public Guid? AssessmentPlanVersionId { get; set; }
    public ComponentCombineRule CombineRule { get; set; }
    public MakeUpPolicy MakeUpPolicy { get; set; }
    public Guid? GradingPolicyVersionId { get; set; }
    public decimal? PassThreshold { get; set; }
    public int MethodVersion { get; set; } = 1;
    public string? IncompleteComponents { get; set; }
    public DateTime FrozenAt { get; set; }
    public Course Course { get; set; } = null!;
}
