// Kimliksiz raporda öğrenci etiketlerini üretir ve serbest metinlerde kalan öğrenci numarası ile adları siler.
using System.Globalization;

namespace SDS.Application.Reports;

public sealed record StudentIdentity(string Number, string FirstName, string LastName);

public static class ReportAnonymizer
{
    public const string Hidden = "[gizlendi]";

    private const int MinimumNumberLength = 4;
    private const int MinimumNameLength = 3;

    private static readonly CompareInfo Turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    public static string Label(int order)
    {
        return $"Öğrenci {order}";
    }

    public static ReportModel Scrub(ReportModel model, IReadOnlyCollection<StudentIdentity> identities)
    {
        var tokens = Tokens(identities);
        var header = new ReportHeader(
            model.Header.TitleLines.Select(line => Scrub(line, tokens)).ToList(),
            model.Header.DocumentFields.Select(field => new ReportField(field.Label, Scrub(field.Value, tokens))).ToList());
        var sections = model.Sections
            .Select(section => section with { Tables = section.Tables.Select(table => Scrub(table, tokens)).ToList() })
            .ToList();
        return new ReportModel(header, sections);
    }

    private static ReportTable Scrub(ReportTable table, IReadOnlyList<string> tokens)
    {
        return table with
        {
            Title = table.Title is null ? null : Scrub(table.Title, tokens),
            Columns = table.Columns.Select(column => column with { Header = Scrub(column.Header, tokens) }).ToList(),
            Rows = table.Rows
                .Select(row => (IReadOnlyList<ReportCell>)row.Select(cell => Scrub(cell, tokens)).ToList())
                .ToList()
        };
    }

    private static ReportCell Scrub(ReportCell cell, IReadOnlyList<string> tokens)
    {
        if (cell.Number.HasValue) return cell;
        return cell with { Text = Scrub(cell.Text, tokens) };
    }

    private static string Scrub(string text, IReadOnlyList<string> tokens)
    {
        foreach (var token in tokens) text = Replace(text, token);
        return text;
    }

    private static string Replace(string text, string token)
    {
        var start = 0;
        while (start < text.Length)
        {
            var index = Turkish.IndexOf(text.AsSpan(start), token, CompareOptions.IgnoreCase, out var length);
            if (index < 0) break;
            var position = start + index;
            text = string.Concat(text.AsSpan(0, position), Hidden, text.AsSpan(position + length));
            start = position + Hidden.Length;
        }
        return text;
    }

    private static IReadOnlyList<string> Tokens(IReadOnlyCollection<StudentIdentity> identities)
    {
        var numbers = identities
            .Select(item => item.Number.Trim())
            .Where(item => item.Length >= MinimumNumberLength);
        var names = identities
            .SelectMany(item => new[] { $"{item.FirstName} {item.LastName}".Trim(), $"{item.LastName} {item.FirstName}".Trim() })
            .Where(item => item.Length >= MinimumNameLength);
        return numbers
            .Concat(names)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(item => item.Length)
            .ToList();
    }
}
