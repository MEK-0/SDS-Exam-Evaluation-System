// Onaylı değerlendirme metnini madde işaretli satırlara ve yapay zekâ onay notuna çevirerek rapor bölümü kurar; sınav ve dönem raporları ortak kullanır.
namespace SDS.Application.Reports;

public sealed record CommentaryReport(string Text, bool AiAssisted, string? Model);

public static class CommentarySectionBuilder
{
    private const int TextSpan = 20;
    private const string Bullet = "• ";

    public static ReportSection? Build(CommentaryReport? commentary, string heading, string sheetName)
    {
        if (commentary is null || string.IsNullOrWhiteSpace(commentary.Text)) return null;
        var rows = commentary.Text
            .Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => (IReadOnlyList<ReportCell>)[ReportCells.Text(AsBullet(line))])
            .ToList();
        if (commentary.AiAssisted) rows.Add([ReportCells.Text(AiNote(commentary.Model))]);
        var table = new ReportTable(null, [new ReportColumn("Değerlendirme", 1, TextSpan)], rows, HasHeader: false);
        return new ReportSection(heading, false, [table], sheetName);
    }

    public static string AiNote(string? model)
    {
        var name = string.IsNullOrWhiteSpace(model) ? "belirtilmemiş" : model.Trim();
        return $"Yapay zekâ (model: {name}) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır.";
    }

    private static string AsBullet(string line)
    {
        if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) return Bullet + line[2..].TrimStart();
        return line;
    }
}
