// Ders değerlendirme planının istek ve yanıt modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.AssessmentPlans;

public sealed class AssessmentGroupComponentRequest
{
    public ExamType Component { get; set; }

    public AssessmentGroup Group { get; set; }

    [Range(0, 100)]
    public int Weight { get; set; }
}

public sealed class AssessmentGroupsRequest
{
    [Range(0, 100)]
    public int MidtermGroupWeight { get; set; }

    [Range(0, 100)]
    public int FinalGroupWeight { get; set; }

    [Range(0, 100)]
    public int MidtermExamWeight { get; set; }

    [Range(0, 100)]
    public int FinalExamWeight { get; set; }

    public List<AssessmentGroupComponentRequest> Components { get; set; } = [];
}

public sealed class SaveAssessmentPlanRequest
{
    public AssessmentGroupsRequest? Groups { get; set; }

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
    IReadOnlyCollection<AssessmentPlanVersionResponse> Versions,
    AssessmentGroupsResponse? Groups = null,
    bool IsLegacy = false);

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
    string CreatedByName,
    AssessmentGroupsResponse? Groups = null);

public sealed record AssessmentGroupMemberResponse(ExamType Component, AssessmentGroup Group, int Weight, decimal EffectiveWeight);

public sealed record AssessmentGroupsResponse(int MidtermGroupWeight, int FinalGroupWeight, IReadOnlyList<AssessmentGroupMemberResponse> Members)
{
    public static AssessmentGroupsResponse From(AssessmentGroupPlan plan)
    {
        var members = plan.Members.Select(item => new AssessmentGroupMemberResponse(item.Component, item.Group, item.SubWeight, plan.EffectiveWeight(item))).ToList();
        return new AssessmentGroupsResponse(plan.MidtermGroupWeight, plan.FinalGroupWeight, members);
    }
}
