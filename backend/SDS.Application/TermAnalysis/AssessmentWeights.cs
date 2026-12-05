// Dönem değerlendirmesinin bileşen ağırlıklarını, açılma koşulunu ve ağırlıklı not hesabını tanımlar.
using SDS.Domain.Entities;

namespace SDS.Application.TermAnalysis;

public sealed record AssessmentWeights(decimal Midterm, decimal Final, decimal Project = 0, decimal Homework = 0, decimal Practice = 0, decimal Quiz = 0)
{
    public static IReadOnlyList<ExamType> Components { get; } = [ExamType.Midterm, ExamType.Final, ExamType.Project, ExamType.Homework, ExamType.Practice, ExamType.Quiz];

    public decimal Total => Components.Sum(For);

    public IReadOnlyList<ExamType> Weighted => Components.Where(item => For(item) > 0).ToList();

    public decimal For(ExamType component)
    {
        return component switch
        {
            ExamType.Midterm => Midterm,
            ExamType.Final => Final,
            ExamType.Project => Project,
            ExamType.Homework => Homework,
            ExamType.Practice => Practice,
            ExamType.Quiz => Quiz,
            _ => 0
        };
    }

    public IReadOnlyList<ExamType> MissingComponents(IReadOnlyCollection<ExamType> completedTypes, bool hasProjectGrades)
    {
        return Weighted.Where(component => !IsSatisfied(component, completedTypes, hasProjectGrades)).ToList();
    }

    public decimal? WeightedScore(Func<ExamType, decimal?> scoreOf)
    {
        var parts = Weighted.Select(component => (Score: scoreOf(component), Weight: For(component))).ToList();
        if (parts.Count == 0 || parts.Any(item => !item.Score.HasValue)) return null;
        var total = parts.Sum(item => item.Score!.Value * item.Weight / 100);
        return Math.Min(100, decimal.Round(total, 2, MidpointRounding.AwayFromZero));
    }

    private static bool IsSatisfied(ExamType component, IReadOnlyCollection<ExamType> completedTypes, bool hasProjectGrades)
    {
        if (component == ExamType.Final) return completedTypes.Contains(ExamType.Final) || completedTypes.Contains(ExamType.MakeUp);
        if (component == ExamType.Project && hasProjectGrades) return true;
        return completedTypes.Contains(component);
    }
}
