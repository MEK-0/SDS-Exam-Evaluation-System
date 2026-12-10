// Kitapçık şıklarını referans kitapçık şıklarına çeviren "A>C,B>A,..." eşlemesini çözer, doğrular ve uygular.
namespace SDS.Application.BookletMapping;

public static class ChoiceMapping
{
    public const string Letters = "ABCDE";
    public const string InvalidMessage = "Şık eşlemesi A-E harflerinin tam ve bire bir bir permütasyonu olmalıdır (örn. A>C,B>A,C>E,D>B,E>D).";

    public static IReadOnlyDictionary<char, char>? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != Letters.Length) return null;
        var map = new Dictionary<char, char>();
        foreach (var part in parts)
        {
            var sides = part.ToUpperInvariant().Split('>', StringSplitOptions.TrimEntries);
            if (sides.Length != 2 || sides[0].Length != 1 || sides[1].Length != 1) return null;
            var (from, to) = (sides[0][0], sides[1][0]);
            if (!Letters.Contains(from) || !Letters.Contains(to) || !map.TryAdd(from, to)) return null;
        }

        return map.Values.Distinct().Count() == Letters.Length ? map : null;
    }

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var map = TryParse(value) ?? throw new ArgumentException(InvalidMessage);
        return Format(map);
    }

    public static string Format(IReadOnlyDictionary<char, char> map)
    {
        return string.Join(",", Letters.Select(letter => $"{letter}>{map[letter]}"));
    }

    public static string Translate(string answer, IReadOnlyDictionary<char, char>? map)
    {
        if (map is null || answer.Length != 1) return answer;
        return map.TryGetValue(char.ToUpperInvariant(answer[0]), out var mapped) ? mapped.ToString() : answer;
    }

    public static IReadOnlySet<string> TranslateAccepted(IEnumerable<string> accepted, IReadOnlyDictionary<char, char>? map)
    {
        return accepted.Select(item => Translate(item.Trim().ToUpperInvariant(), map)).ToHashSet();
    }
}
