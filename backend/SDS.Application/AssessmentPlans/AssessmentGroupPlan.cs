// Vize ve final grubundan oluşan değerlendirme planını doğrular, etkin düz ağırlıklara çevirir ve grup puanlarını türetir.
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;

namespace SDS.Application.AssessmentPlans;

public sealed record AssessmentGroupMember(ExamType Component, AssessmentGroup Group, int SubWeight);

public sealed record AssessmentGroupScores(decimal? Midterm, decimal? Final);

public sealed record AssessmentGroupPlan(int MidtermGroupWeight, int FinalGroupWeight, IReadOnlyList<AssessmentGroupMember> Members)
{
    public static IReadOnlyList<ExamType> OtherComponents { get; } = [ExamType.Project, ExamType.Homework, ExamType.Practice, ExamType.Quiz];

    public static AssessmentGroupPlan Create(AssessmentGroupsRequest request)
    {
        if (request.MidtermGroupWeight is < 0 or > 100 || request.FinalGroupWeight is < 0 or > 100)
        {
            throw new ArgumentException("Grup ağırlıkları 0 ile 100 arasında tam sayı olmalıdır.");
        }
        if (request.MidtermGroupWeight + request.FinalGroupWeight != 100) throw new ArgumentException("Vize ve final grup ağırlıklarının toplamı tam 100 olmalıdır.");
        var members = new List<AssessmentGroupMember>
        {
            new(ExamType.Midterm, AssessmentGroup.Midterm, request.MidtermExamWeight),
            new(ExamType.Final, AssessmentGroup.Final, request.FinalExamWeight)
        };
        var seen = new HashSet<ExamType>();
        foreach (var item in request.Components)
        {
            if (!OtherComponents.Contains(item.Component)) throw new ArgumentException("Yalnızca proje, ödev, uygulama ve kısa sınav bir gruba eklenebilir.");
            if (!Enum.IsDefined(item.Group)) throw new ArgumentException("Geçersiz grup.");
            if (!seen.Add(item.Component)) throw new ArgumentException("Bir bileşen yalnızca bir gruba eklenebilir.");
            members.Add(new AssessmentGroupMember(item.Component, item.Group, item.Weight));
        }
        if (members.Any(item => item.SubWeight is < 0 or > 100)) throw new ArgumentException("Alt ağırlıklar 0 ile 100 arasında tam sayı olmalıdır.");
        var plan = new AssessmentGroupPlan(request.MidtermGroupWeight, request.FinalGroupWeight, members);
        foreach (var group in Enum.GetValues<AssessmentGroup>())
        {
            if (plan.GroupWeight(group) == 0) continue;
            var total = members.Where(item => item.Group == group).Sum(item => item.SubWeight);
            if (total != 100) throw new ArgumentException($"{GroupName(group)} grubunun alt ağırlıklarının toplamı tam 100 olmalıdır.");
        }
        return plan.NormalizeEmptyGroups();
    }

    public static AssessmentGroupPlan? FromVersion(CourseAssessmentPlanVersion version)
    {
        if (version.MidtermGroupWeight is null || version.FinalGroupWeight is null) return null;
        var members = new List<AssessmentGroupMember>
        {
            new(ExamType.Midterm, AssessmentGroup.Midterm, version.MidtermSubWeight ?? 0),
            new(ExamType.Final, AssessmentGroup.Final, version.FinalSubWeight ?? 0)
        };
        void Add(ExamType type, AssessmentGroup? group, int? weight)
        {
            if (group.HasValue) members.Add(new AssessmentGroupMember(type, group.Value, weight ?? 0));
        }
        Add(ExamType.Project, version.ProjectGroup, version.ProjectSubWeight);
        Add(ExamType.Homework, version.HomeworkGroup, version.HomeworkSubWeight);
        Add(ExamType.Practice, version.PracticeGroup, version.PracticeSubWeight);
        Add(ExamType.Quiz, version.QuizGroup, version.QuizSubWeight);
        return new AssessmentGroupPlan(version.MidtermGroupWeight.Value, version.FinalGroupWeight.Value, members);
    }

    public int GroupWeight(AssessmentGroup group)
    {
        return group == AssessmentGroup.Midterm ? MidtermGroupWeight : FinalGroupWeight;
    }

    public decimal EffectiveWeight(AssessmentGroupMember member)
    {
        return GroupWeight(member.Group) * (decimal)member.SubWeight / 100;
    }

    public decimal EffectiveWeight(ExamType component)
    {
        var member = Members.SingleOrDefault(item => item.Component == component);
        return member is null ? 0 : EffectiveWeight(member);
    }

    public AssessmentWeights ToWeights()
    {
        return new AssessmentWeights(
            EffectiveWeight(ExamType.Midterm),
            EffectiveWeight(ExamType.Final),
            EffectiveWeight(ExamType.Project),
            EffectiveWeight(ExamType.Homework),
            EffectiveWeight(ExamType.Practice),
            EffectiveWeight(ExamType.Quiz));
    }

    public void Apply(CourseAssessmentPlanVersion version)
    {
        var weights = ToWeights();
        version.MidtermWeight = weights.Midterm;
        version.FinalWeight = weights.Final;
        version.ProjectWeight = weights.Project;
        version.HomeworkWeight = weights.Homework;
        version.PracticeWeight = weights.Practice;
        version.QuizWeight = weights.Quiz;
        version.MidtermGroupWeight = MidtermGroupWeight;
        version.FinalGroupWeight = FinalGroupWeight;
        version.MidtermSubWeight = SubWeightOf(ExamType.Midterm);
        version.FinalSubWeight = SubWeightOf(ExamType.Final);
        version.ProjectGroup = GroupOf(ExamType.Project);
        version.ProjectSubWeight = GroupOf(ExamType.Project) is null ? null : SubWeightOf(ExamType.Project);
        version.HomeworkGroup = GroupOf(ExamType.Homework);
        version.HomeworkSubWeight = GroupOf(ExamType.Homework) is null ? null : SubWeightOf(ExamType.Homework);
        version.PracticeGroup = GroupOf(ExamType.Practice);
        version.PracticeSubWeight = GroupOf(ExamType.Practice) is null ? null : SubWeightOf(ExamType.Practice);
        version.QuizGroup = GroupOf(ExamType.Quiz);
        version.QuizSubWeight = GroupOf(ExamType.Quiz) is null ? null : SubWeightOf(ExamType.Quiz);
    }

    public AssessmentGroupScores GroupScores(Func<ExamType, decimal?> scoreOf)
    {
        return new AssessmentGroupScores(GroupScore(AssessmentGroup.Midterm, scoreOf), GroupScore(AssessmentGroup.Final, scoreOf));
    }

    public string Describe()
    {
        var parts = Enum.GetValues<AssessmentGroup>().Select(group =>
        {
            var members = Members.Where(item => item.Group == group).Select(item => $"{item.Component}={item.SubWeight}");
            return $"{group}:{GroupWeight(group)}({string.Join(",", members)})";
        });
        return $"Groups={string.Join(";", parts)}";
    }

    public static string GroupName(AssessmentGroup group)
    {
        return group == AssessmentGroup.Midterm ? "Vize" : "Final";
    }

    private decimal? GroupScore(AssessmentGroup group, Func<ExamType, decimal?> scoreOf)
    {
        var weighted = Members.Where(item => item.Group == group && item.SubWeight > 0).ToList();
        if (GroupWeight(group) == 0 || weighted.Count == 0) return null;
        var scores = weighted.Select(item => (Score: scoreOf(item.Component), item.SubWeight)).ToList();
        if (scores.Any(item => !item.Score.HasValue)) return null;
        var total = scores.Sum(item => item.Score!.Value * item.SubWeight / 100);
        return Math.Min(100, decimal.Round(total, 2, MidpointRounding.AwayFromZero));
    }

    private int SubWeightOf(ExamType component)
    {
        return Members.SingleOrDefault(item => item.Component == component)?.SubWeight ?? 0;
    }

    private AssessmentGroup? GroupOf(ExamType component)
    {
        return Members.SingleOrDefault(item => item.Component == component)?.Group;
    }

    private AssessmentGroupPlan NormalizeEmptyGroups()
    {
        var members = Members.Select(item => GroupWeight(item.Group) == 0 ? item with { SubWeight = 0 } : item).ToList();
        return this with { Members = members };
    }
}
