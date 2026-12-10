// Örnek kâğıt için her gruptan istenen sayıda öğrenciyi çakışmadan seçer; eşitlikte öğrenci numarası sırası kullanılır.
namespace SDS.Application.Reports;

public sealed record SampleCandidate(Guid StudentId, string StudentNumber, decimal Score);

public sealed record SampleSelection(string Level, SampleCandidate Candidate);

public static class SamplePaperSelector
{
    public const string Highest = "En yüksek";
    public const string Median = "Ortanca";
    public const string Lowest = "En düşük";
    public const int DefaultPerGroup = 3;
    public const int MinimumPerGroup = 1;
    public const int MaximumPerGroup = 10;
    public const string InvalidPerGroupMessage = "Her gruptan öğrenci sayısı 1 ile 10 arasında bir tam sayı olmalıdır.";

    public static int ParsePerGroup(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return DefaultPerGroup;
        if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var perGroup))
        {
            throw new ArgumentException(InvalidPerGroupMessage);
        }

        EnsureValid(perGroup);
        return perGroup;
    }

    public static void EnsureValid(int perGroup)
    {
        if (perGroup < MinimumPerGroup || perGroup > MaximumPerGroup) throw new ArgumentException(InvalidPerGroupMessage);
    }

    public static bool IsShort(int availableCount, int perGroup) => availableCount < perGroup * 3;

    public static string ShortageMessage(int availableCount, int perGroup)
    {
        return $"İstenen öğrenci sayısı karşılanamadı: her gruptan {perGroup} öğrenci için {perGroup * 3} değerlendirilmiş öğrenci gerekir, {availableCount} öğrenci bulundu. Öğrenciler gruplara çakışmadan dağıtıldı.";
    }

    public static IReadOnlyList<SampleSelection> Select(IReadOnlyCollection<SampleCandidate> candidates, int perGroup = DefaultPerGroup)
    {
        EnsureValid(perGroup);
        var ordered = candidates
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
        var count = ordered.Count;
        if (count == 0) return [];
        var (high, median, low) = Sizes(count, perGroup);
        var selections = new List<SampleSelection>();
        selections.AddRange(ordered.Take(high).Select(item => new SampleSelection(Highest, item)));
        var lowStart = count - low;
        foreach (var index in MedianIndexes(count, high, lowStart, median)) selections.Add(new SampleSelection(Median, ordered[index]));
        selections.AddRange(ordered.Skip(lowStart).Select(item => new SampleSelection(Lowest, item)));
        return selections;
    }

    private static (int High, int Median, int Low) Sizes(int count, int perGroup)
    {
        if (count >= perGroup * 3) return (perGroup, perGroup, perGroup);
        var baseSize = count / 3;
        var remainder = count % 3;
        return (baseSize + (remainder > 0 ? 1 : 0), baseSize, baseSize + (remainder > 1 ? 1 : 0));
    }

    private static IEnumerable<int> MedianIndexes(int count, int firstFree, int endFree, int size)
    {
        if (size == 0) return [];
        var center = Math.Clamp(count / 2, firstFree, endFree - 1);
        var picked = new List<int> { center };
        for (var step = 1; picked.Count < size; step++)
        {
            if (center - step >= firstFree && picked.Count < size) picked.Add(center - step);
            if (center + step < endFree && picked.Count < size) picked.Add(center + step);
        }

        return picked.Order();
    }
}
