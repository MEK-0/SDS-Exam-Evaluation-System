// Rapor hücrelerini yuvarlanmış değer ve görünen metniyle üretir.
using System.Globalization;
using System.Text;
using SDS.Application.Analysis;

namespace SDS.Application.Reports;

public static class ReportCells
{
    public const string Missing = "—";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static ReportCell Text(string? value)
    {
        return new ReportCell(string.IsNullOrWhiteSpace(value) ? Missing : Clean(value));
    }

    public static ReportCell Blank()
    {
        return new ReportCell(string.Empty);
    }

    public static ReportCell Number(decimal? value)
    {
        if (!value.HasValue) return new ReportCell(Missing);
        var rounded = AnalysisRounding.Round(value.Value);
        return new ReportCell(Format(rounded), rounded, ReportCellKind.Number);
    }

    public static ReportCell Percent(decimal? value)
    {
        if (!value.HasValue) return new ReportCell(Missing);
        var rounded = AnalysisRounding.Round(value.Value);
        return new ReportCell($"%{Format(rounded)}", rounded, ReportCellKind.Percent);
    }

    public static string Format(decimal value)
    {
        return AnalysisRounding.Round(value).ToString("0.##", Turkish);
    }

    public static string Date(DateOnly? value)
    {
        return value.HasValue ? value.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : Missing;
    }

    public static string Upper(string value)
    {
        return value.ToUpper(Turkish);
    }

    public static string Clean(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current == '\r') continue;
            if (current == '\t') builder.Append(' ');
            else if (current == '\n') builder.Append(current);
            else if (char.IsHighSurrogate(current) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1])) builder.Append(current).Append(value[++index]);
            else if (!char.IsControl(current) && !char.IsSurrogate(current) && current < '￾') builder.Append(current);
        }
        return builder.ToString();
    }
}
