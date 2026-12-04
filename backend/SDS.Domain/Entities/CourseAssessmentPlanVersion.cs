// Dersin değişmez değerlendirme planı sürümünü (bileşen ağırlıkları, bütünleme ve birleştirme seçeneği) tanımlar.
namespace SDS.Domain.Entities;

public sealed class CourseAssessmentPlanVersion
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public int VersionNo { get; set; }
    public decimal MidtermWeight { get; set; }
    public decimal FinalWeight { get; set; }
    public decimal ProjectWeight { get; set; }
    public decimal HomeworkWeight { get; set; }
    public decimal PracticeWeight { get; set; }
    public decimal QuizWeight { get; set; }
    public PlanMakeUpRule MakeUpRule { get; set; } = PlanMakeUpRule.FacultyRule;
    public ComponentCombineRule CombineRule { get; set; } = ComponentCombineRule.Average;
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Course Course { get; set; } = null!;
}

public enum PlanMakeUpRule
{
    FacultyRule,
    ReplacesFinal,
    OnlyIfHigher
}

public enum ComponentCombineRule
{
    Average,
    Latest
}
