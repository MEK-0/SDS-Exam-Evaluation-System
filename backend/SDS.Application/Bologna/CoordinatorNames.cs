// Koordinatör adından unvanı ayırır, adı düzenler ve kullanıcı adını türetir.
using System.Text;
using System.Text.RegularExpressions;

namespace SDS.Application.Bologna;

public static partial class CoordinatorNames
{
    private const string Domain = "@sds.local";

    public static string StripTitle(string value)
    {
        var normalized = BolognaCatalogBuilder.Normalize(value);
        var title = TitlePrefix().Match(ToTurkishUpper(normalized));
        return normalized[title.Length..].Trim();
    }

    public static string ToDisplayName(string value)
    {
        var words = BolognaCatalogBuilder.Normalize(value).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(word => word[..1] + ToTurkishLower(word[1..])));
    }

    public static string? ToUsername(string fullName)
    {
        var words = BolognaCatalogBuilder.Normalize(fullName)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Simplify)
            .Where(word => word.Length > 0)
            .ToList();
        if (words.Count == 0) return null;
        return (words.Count == 1 ? words[0] : $"{words[0]}.{words[^1]}") + Domain;
    }

    public static string? ResolveUsername(string? username, string? fullName)
    {
        var value = string.IsNullOrWhiteSpace(username)
            ? ToUsername(StripTitle(fullName ?? string.Empty))
            : username.Trim().ToLowerInvariant();
        if (value is null || value.Length <= Domain.Length || value.Length > 64) return null;
        return value.IndexOf('@') == value.Length - Domain.Length && value.EndsWith(Domain, StringComparison.Ordinal) ? value : null;
    }

    public static string DisplayNameFor(string? fullName, string username)
    {
        var name = StripTitle(fullName ?? string.Empty);
        if (name.Length > 0) return ToDisplayName(name);
        var words = username.Split('@')[0].Split('.', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    private static string ToTurkishLower(string value) => value.Replace('I', 'ı').Replace('İ', 'i').ToLowerInvariant();

    private static string ToTurkishUpper(string value) => value.Replace('i', 'İ').Replace('ı', 'I').ToUpperInvariant();

    private static string Simplify(string word)
    {
        var builder = new StringBuilder();
        foreach (var letter in ToTurkishLower(word))
        {
            var simple = letter switch
            {
                'ç' => 'c',
                'ğ' => 'g',
                'ı' => 'i',
                'ö' => 'o',
                'ş' => 's',
                'ü' => 'u',
                'â' => 'a',
                'î' => 'i',
                'û' => 'u',
                _ => letter
            };
            if (simple is >= 'a' and <= 'z' or >= '0' and <= '9') builder.Append(simple);
        }
        return builder.ToString();
    }

    [GeneratedRegex(@"^(?:(?:PROF|DOÇ|DR|ARŞ|ÖĞR|GÖR|YRD|UZM)\.\s*|ÜYESİ\s+|ÖĞRETİM\s+(?:ÜYESİ|GÖREVLİSİ)\s+|ARAŞTIRMA\s+GÖREVLİSİ\s+)+")]
    private static partial Regex TitlePrefix();
}
