// Madde güçlüğü, ayırt edicilik, çeldirici işaretleri ve açık uçlu puan dağılımını hesaplar.
namespace SDS.Application.Analysis;

public sealed record ItemResponseInput(
    Guid StudentId,
    string StudentNumber,
    decimal TotalScore,
    decimal Earned,
    decimal Maximum,
    bool IsCorrect,
    bool IsBlank,
    string Choice = "");

public sealed record ItemStatistics(
    int CorrectCount,
    int WrongCount,
    int BlankCount,
    decimal? CorrectRate,
    decimal? WrongRate,
    decimal? BlankRate,
    decimal? Difficulty,
    int? DifficultyLevel,
    decimal? Discrimination,
    string? DiscriminationNote,
    decimal? AverageEarned);

public sealed record ItemGroups(IReadOnlyList<ItemResponseInput> Upper, IReadOnlyList<ItemResponseInput> Lower);

public sealed record OpenEndedBandResponse(string Label, int Count, decimal Percentage);

public static class ItemAnalysisCalculator
{
    public const int MinimumGroupAnalysisCount = 20;
    public const decimal GroupRatio = 0.27m;
    public const decimal NonFunctionalPercentage = 5m;
    public const string InsufficientData = "Yetersiz veri";

    public static ItemStatistics Calculate(IReadOnlyCollection<ItemResponseInput> responses)
    {
        var count = responses.Count;
        var correct = responses.Count(item => item.IsCorrect);
        var blank = responses.Count(item => item.IsBlank);
        var wrong = count - correct - blank;
        var difficulty = Ratio(responses);
        var groups = Groups(responses);
        var discrimination = groups is null ? null : Ratio(groups.Upper) - Ratio(groups.Lower);
        return new ItemStatistics(
            correct,
            wrong,
            blank,
            Rate(correct, count),
            Rate(wrong, count),
            Rate(blank, count),
            AnalysisRounding.Round(difficulty),
            DifficultyLevel(difficulty),
            AnalysisRounding.Round(discrimination),
            discrimination is null ? InsufficientData : null,
            count == 0 ? null : AnalysisRounding.Round(responses.Average(item => item.Earned)));
    }

    public static ItemGroups? Groups(IReadOnlyCollection<ItemResponseInput> responses)
    {
        if (responses.Count < MinimumGroupAnalysisCount) return null;
        var size = (int)Math.Round(GroupRatio * responses.Count, MidpointRounding.AwayFromZero);
        var ordered = responses
            .OrderByDescending(item => item.TotalScore)
            .ThenBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
        return new ItemGroups(ordered.Take(size).ToList(), ordered.TakeLast(size).ToList());
    }

    public static int? DifficultyLevel(decimal? difficulty)
    {
        if (!difficulty.HasValue) return null;
        return difficulty.Value switch
        {
            >= 0.80m => 1,
            >= 0.60m => 2,
            >= 0.40m => 3,
            >= 0.20m => 4,
            _ => 5
        };
    }

    public static bool IsNonFunctional(bool isCorrect, int selectedCount, int participatingCount)
    {
        return !isCorrect && participatingCount > 0 && selectedCount * 100m / participatingCount < NonFunctionalPercentage;
    }

    public static bool NeedsReview(bool isCorrect, int? upperCount, int? lowerCount)
    {
        return !isCorrect && upperCount > lowerCount;
    }

    public static IReadOnlyList<OpenEndedBandResponse> OpenEndedBands(IReadOnlyCollection<decimal> points, decimal maximum)
    {
        var ratios = maximum <= 0 ? [] : points.Select(item => item * 100m / maximum).ToList();
        var bands = new (string Label, Func<decimal, bool> Contains)[]
        {
            ("0", ratio => ratio <= 0),
            ("%1–25", ratio => ratio > 0 && ratio <= 25),
            ("%26–50", ratio => ratio > 25 && ratio <= 50),
            ("%51–75", ratio => ratio > 50 && ratio <= 75),
            ("%76–99", ratio => ratio > 75 && ratio < 100),
            ("Tam", ratio => ratio >= 100)
        };
        return bands
            .Select(band =>
            {
                var count = ratios.Count(band.Contains);
                return new OpenEndedBandResponse(band.Label, count, AnalysisRounding.Percentage(count, ratios.Count));
            })
            .ToList();
    }

    private static decimal? Ratio(IReadOnlyCollection<ItemResponseInput> responses)
    {
        var maximum = responses.Sum(item => item.Maximum);
        return maximum == 0 ? null : responses.Sum(item => item.Earned) / maximum;
    }

    private static decimal? Rate(int part, int total)
    {
        return total == 0 ? null : AnalysisRounding.Percentage(part, total);
    }
}
