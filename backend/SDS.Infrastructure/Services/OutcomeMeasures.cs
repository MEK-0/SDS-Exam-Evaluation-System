// Sınav analizinin çıktı satırlarını dönem toplamında kullanılan alınan/dağıtılan puan ölçülerine çevirir.
using SDS.Application.Analysis;
using SDS.Application.TermComparison;

namespace SDS.Infrastructure.Services;

internal static class OutcomeMeasures
{
    public static IReadOnlyList<ExamOutcomeMeasure> From(AnalysisResponse response)
    {
        return response.LearningOutcomes
            .Select(item => new ExamOutcomeMeasure(item.Id, item.SuccessRate, Distributed(item.Contributions ?? [])))
            .ToList();
    }

    public static IReadOnlyList<ExamOutcomeMeasure> From(IReadOnlyCollection<StudentOutcomeResponse> outcomes)
    {
        return outcomes
            .Select(item => new ExamOutcomeMeasure(item.Id, item.SuccessRate, Distributed(item.Contributions)))
            .ToList();
    }

    private static decimal Distributed(IReadOnlyCollection<OutcomeContributionResponse> contributions)
    {
        return contributions
            .Where(item => !item.IsExcluded && item.SuccessRate.HasValue)
            .Sum(item => item.Points * item.SharePercent / 100m);
    }
}
