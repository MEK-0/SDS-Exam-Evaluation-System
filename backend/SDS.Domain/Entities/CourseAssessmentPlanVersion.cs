// Dersin değişmez değerlendirme planı sürümünü (etkin düz ağırlıklar, isteğe bağlı vize/final grup yapısı, bütünleme ve birleştirme seçeneği) tanımlar.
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
    public int? MidtermGroupWeight { get; set; }
    public int? FinalGroupWeight { get; set; }
    public int? MidtermSubWeight { get; set; }
    public int? FinalSubWeight { get; set; }
    public AssessmentGroup? ProjectGroup { get; set; }
    public int? ProjectSubWeight { get; set; }
    public AssessmentGroup? HomeworkGroup { get; set; }
    public int? HomeworkSubWeight { get; set; }
    public AssessmentGroup? PracticeGroup { get; set; }
    public int? PracticeSubWeight { get; set; }
    public AssessmentGroup? QuizGroup { get; set; }
    public int? QuizSubWeight { get; set; }
    public PlanMakeUpRule MakeUpRule { get; set; } = PlanMakeUpRule.FacultyRule;
    public ComponentCombineRule CombineRule { get; set; } = ComponentCombineRule.Average;
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Course Course { get; set; } = null!;
}

public enum AssessmentGroup
{
    Midterm,
    Final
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
