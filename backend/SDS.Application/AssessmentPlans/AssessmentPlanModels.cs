// Ders değerlendirme planının istek ve yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.AssessmentPlans;

public sealed class SaveAssessmentPlanRequest
{
    [Range(0, 100)]
    public decimal MidtermWeight { get; set; }

    [Range(0, 100)]
    public decimal FinalWeight { get; set; }

    [Range(0, 100)]
    public decimal ProjectWeight { get; set; }

    [Range(0, 100)]
    public decimal HomeworkWeight { get; set; }

    [Range(0, 100)]
    public decimal PracticeWeight { get; set; }

    [Range(0, 100)]
    public decimal QuizWeight { get; set; }

    public PlanMakeUpRule MakeUpRule { get; set; } = PlanMakeUpRule.FacultyRule;

    public ComponentCombineRule CombineRule { get; set; } = ComponentCombineRule.Average;

    [StringLength(1000)]
    public string Reason { get; set; } = string.Empty;
}

public sealed record AssessmentPlanResponse(
    Guid CourseId,
    bool IsDefault,
    Guid? VersionId,
    int VersionNo,
    decimal MidtermWeight,
    decimal FinalWeight,
    decimal ProjectWeight,
    decimal HomeworkWeight,
    decimal PracticeWeight,
    decimal QuizWeight,
    PlanMakeUpRule MakeUpRule,
    MakeUpPolicy EffectiveMakeUpPolicy,
    ComponentCombineRule CombineRule,
    bool CanEdit,
    bool IsLocked,
    TermStatus TermStatus,
    IReadOnlyCollection<AssessmentPlanVersionResponse> Versions);

public sealed record AssessmentPlanVersionResponse(
    Guid Id,
    int VersionNo,
    decimal MidtermWeight,
    decimal FinalWeight,
    decimal ProjectWeight,
    decimal HomeworkWeight,
    decimal PracticeWeight,
    decimal QuizWeight,
    PlanMakeUpRule MakeUpRule,
    ComponentCombineRule CombineRule,
    string Reason,
    DateTime CreatedAt,
    string CreatedByName);
