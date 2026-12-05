// Dönem öğrenme çıktısı başarısını alınan/dağıtılan puandan hesaplar ve sürümler arasındaki tanım farklarını bulur.
using SDS.Application.Analysis;

namespace SDS.Application.TermComparison;

public sealed record ExamOutcomeMeasure(Guid OutcomeId, decimal? SuccessRate, decimal DistributedPoints);

public static class TermComparisonCalculator
{
    public static IReadOnlyList<TermOutcomeValue> CombineOutcomes(IReadOnlyCollection<ExamOutcomeMeasure> measures)
    {
        return measures
            .GroupBy(item => item.OutcomeId)
            .Select(group =>
            {
                var measured = group.Where(item => item.SuccessRate.HasValue && item.DistributedPoints > 0).ToList();
                var distributed = measured.Sum(item => item.DistributedPoints);
                var weighted = measured.Sum(item => item.SuccessRate!.Value * item.DistributedPoints);
                decimal? successRate = distributed == 0 ? null : AnalysisRounding.Round(weighted / distributed);
                return new TermOutcomeValue(group.Key, successRate, AnalysisRounding.Round(weighted / 100m), AnalysisRounding.Round(distributed));
            })
            .ToList();
    }

    public static IReadOnlyList<OutcomeDefinitionChange> DefinitionChanges(IReadOnlyCollection<ComparisonOutcome> outcomes)
    {
        var versions = outcomes.Select(item => item.VersionNo).Distinct().OrderBy(item => item).ToList();
        if (versions.Count < 2) return [];
        return outcomes
            .GroupBy(item => item.Code, StringComparer.Ordinal)
            .Select(group => new OutcomeDefinitionChange(
                group.Key,
                versions
                    .Select(version => new OutcomeDefinitionVersion(version, group.FirstOrDefault(item => item.VersionNo == version)?.Description))
                    .ToList()))
            .Where(change => change.Versions.Select(item => item.Description).Distinct(StringComparer.Ordinal).Count() > 1)
            .OrderBy(change => change.Code, StringComparer.Ordinal)
            .ToList();
    }

    public static IReadOnlyList<TermComparisonRow> MarkVersionChanges(IReadOnlyList<TermComparisonRow> rows)
    {
        IReadOnlyList<int>? previous = null;
        var marked = new List<TermComparisonRow>();
        foreach (var row in rows)
        {
            if (row.OutcomeVersionNos.Count == 0)
            {
                marked.Add(row);
                continue;
            }

            marked.Add(row with { OutcomeVersionChanged = previous is not null && !previous.SequenceEqual(row.OutcomeVersionNos) });
            previous = row.OutcomeVersionNos;
        }

        return marked;
    }
}
