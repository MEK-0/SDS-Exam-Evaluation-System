// Sınıf geneli puan istatistiklerini, geçme sayısını, harf dağılımını ve form puan aralıklarını hesaplar.
namespace SDS.Application.Analysis;

public sealed record ScoreStatistics(decimal? Average, decimal? Median, decimal? StandardDeviation, decimal? Minimum, decimal? Maximum);

public sealed record PassStatistics(int PassedCount, decimal? Rate);

public sealed record LetterCountResponse(string Letter, int Count, decimal Percentage);

public sealed record ScoreRangeResponse(string Label, int Count, decimal Percentage);

public static class ClassStatisticsCalculator
{
    private const string FailingLetter = "FF";

    public static IReadOnlyList<string> Letters { get; } = ["AA", "BA", "BB", "CB", "CC", "DC", FailingLetter];

    private static readonly (decimal Lower, string Label)[] FormRanges =
    [
        (0, "0–15"),
        (16, "16–49"),
        (50, "50–54"),
        (55, "55–59"),
        (60, "60–65"),
        (66, "66–72"),
        (73, "73–79"),
        (80, "80–87"),
        (88, "88–100")
    ];

    public static ScoreStatistics Describe(IReadOnlyCollection<decimal> scores)
    {
        if (scores.Count == 0) return new ScoreStatistics(null, null, null, null, null);
        var ordered = scores.OrderBy(item => item).ToList();
        var middle = ordered.Count / 2;
        var average = ordered.Average();
        var median = ordered.Count % 2 == 1 ? ordered[middle] : (ordered[middle - 1] + ordered[middle]) / 2m;
        var variance = ordered.Sum(score => Math.Pow((double)(score - average), 2)) / ordered.Count;
        return new ScoreStatistics(average, median, (decimal)Math.Sqrt(variance), ordered[0], ordered[^1]);
    }

    public static PassStatistics Pass(IReadOnlyCollection<decimal> scores, decimal passMinimum)
    {
        return Rate(scores.Count(score => score >= passMinimum), scores.Count);
    }

    public static PassStatistics PassByLetter(IReadOnlyCollection<string?> letters)
    {
        return Rate(letters.Count(letter => letter is not null && letter != FailingLetter), letters.Count);
    }

    public static IReadOnlyList<LetterCountResponse> LetterDistribution(IReadOnlyCollection<string> letters)
    {
        return Letters
            .Select(letter =>
            {
                var count = letters.Count(item => item == letter);
                return new LetterCountResponse(letter, count, AnalysisRounding.Percentage(count, letters.Count));
            })
            .ToList();
    }

    public static IReadOnlyList<ScoreRangeResponse> ScoreRanges(IReadOnlyCollection<decimal> scores)
    {
        return FormRanges
            .Select((range, index) =>
            {
                var upper = index + 1 < FormRanges.Length ? FormRanges[index + 1].Lower : (decimal?)null;
                var count = scores.Count(score => score >= range.Lower && (upper is null || score < upper));
                return new ScoreRangeResponse(range.Label, count, AnalysisRounding.Percentage(count, scores.Count));
            })
            .ToList();
    }

    public static decimal? AverageExcludingLowScores(IReadOnlyCollection<decimal> scores)
    {
        var included = scores.Where(score => score >= FormRanges[1].Lower).ToList();
        return included.Count == 0 ? null : AnalysisRounding.Round(included.Average());
    }

    private static PassStatistics Rate(int passed, int total)
    {
        return new PassStatistics(passed, total == 0 ? null : passed * 100m / total);
    }
}
