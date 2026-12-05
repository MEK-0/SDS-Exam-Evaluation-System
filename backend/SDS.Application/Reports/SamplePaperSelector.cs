// Örnek kâğıt için en yüksek, ortanca ve en düşük notlu öğrencileri seçer; eşitlikte öğrenci numarası sırası kullanılır.
namespace SDS.Application.Reports;

public sealed record SampleCandidate(Guid StudentId, string StudentNumber, decimal Score);

public sealed record SampleSelection(string Level, SampleCandidate Candidate);

public static class SamplePaperSelector
{
    public const string Highest = "En yüksek";
    public const string Median = "Ortanca";
    public const string Lowest = "En düşük";

    public static IReadOnlyList<SampleSelection> Select(IReadOnlyCollection<SampleCandidate> candidates)
    {
        var ordered = candidates
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
        if (ordered.Count == 0) return [];
        var selections = new List<SampleSelection> { new(Highest, ordered[0]) };
        if (ordered.Count >= 3) selections.Add(new SampleSelection(Median, ordered[ordered.Count / 2]));
        if (ordered.Count >= 2) selections.Add(new SampleSelection(Lowest, ordered[^1]));
        return selections;
    }
}
