// Bologna program listesi ve ders ayrıntısı HTML sayfalarını ayrıştırır.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using SDS.Application.Bologna;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Importing;

public sealed record BolognaProgramRow(string DetailId, string Code, string Name, int Semester, decimal? Ects, CatalogCourseType? Type, string? Coordinator);

public static partial class BolognaHtmlParser
{
    private const string ProgramError = "Bologna program sayfası okunamadı: sayfa düzeni tanınmadı.";
    private const string DetailError = "Bologna ders sayfası okunamadı: öğrenme çıktısı tablosu tanınmadı.";

    public static IReadOnlyList<BolognaProgramRow> ParseProgram(string html)
    {
        var page = Strip(html);
        var rows = new List<BolognaProgramRow>();
        foreach (Match table in Table().Matches(page))
        {
            var header = Headers(table.Value);
            var semester = SemesterHeader().Match(header);
            if (!semester.Success || !IsCourseTable(header)) continue;
            foreach (Match row in Row().Matches(table.Value))
            {
                var detail = DetailId().Match(row.Value);
                if (!detail.Success) continue;
                var cells = Cells(row.Value);
                if (cells.Count != 5 || cells[0].Length == 0 || cells[1].Length == 0) throw new BolognaUnavailableException(ProgramError);
                var ects = decimal.TryParse(cells[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : (decimal?)null;
                rows.Add(new BolognaProgramRow(
                    detail.Groups[1].Value,
                    cells[0],
                    cells[1],
                    int.Parse(semester.Groups[1].Value, CultureInfo.InvariantCulture),
                    ects,
                    BolognaCatalogBuilder.ParseType(cells[3]),
                    cells[4].Length == 0 ? null : cells[4]));
            }
        }
        if (rows.Count == 0 || rows.Count != DetailId().Matches(page).Count) throw new BolognaUnavailableException(ProgramError);
        return rows;
    }

    public static IReadOnlyList<BolognaOutcome> ParseOutcomes(string html, string expectedCourseCode)
    {
        var page = Strip(html);
        if (!Cells(page).Contains(expectedCourseCode)) throw new BolognaUnavailableException(DetailError);
        foreach (Match table in Table().Matches(page))
        {
            var header = Headers(table.Value);
            if (!IsOutcomeTable(header)) continue;
            var outcomes = new List<BolognaOutcome>();
            foreach (Match row in Row().Matches(table.Value))
            {
                var cells = Cells(row.Value);
                if (cells.Count >= 2 && cells[1].Length > 0) outcomes.Add(new BolognaOutcome(cells[0], cells[1]));
            }
            return outcomes;
        }
        throw new BolognaUnavailableException(DetailError);
    }

    private static bool IsCourseTable(string header)
    {
        return header.Contains("Dersin Kodu") && header.Contains("Ders Adı") && header.Contains("AKTS") && header.Contains("Koordinatör");
    }

    private static bool IsOutcomeTable(string header)
    {
        return header.Contains("DERS ÖĞRENİM ÇIKTILARI") && !header.Contains("PROGRAM ÇIKTILARI") && header.Contains("NO | ÖĞRENİM ÇIKTI");
    }

    private static string Strip(string html) => Hidden().Replace(html, string.Empty);

    private static string Headers(string table) => string.Join(" | ", HeaderCell().Matches(table).Select(match => Clean(match.Groups[1].Value)));

    private static List<string> Cells(string fragment) => DataCell().Matches(fragment).Select(match => Clean(match.Groups[1].Value)).ToList();

    private static string Clean(string fragment) => BolognaCatalogBuilder.Normalize(WebUtility.HtmlDecode(Tag().Replace(fragment, " ")));

    [GeneratedRegex(@"<!--.*?-->|<script\b.*?</script>|<style\b.*?</style>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Hidden();

    [GeneratedRegex(@"<table\b[^>]*>.*?</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Table();

    [GeneratedRegex(@"<tr\b[^>]*>.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Row();

    [GeneratedRegex(@"<th\b[^>]*>(.*?)</th>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeaderCell();

    [GeneratedRegex(@"<td\b[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex DataCell();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"sDgetir\('(\d{1,10})'\)")]
    private static partial Regex DetailId();

    [GeneratedRegex(@"Dönem (\d{1,2})")]
    private static partial Regex SemesterHeader();
}
