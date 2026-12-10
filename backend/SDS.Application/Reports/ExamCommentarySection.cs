// Öğretim elemanının onayladığı değerlendirme metnini rapora "Değerlendirme ve İyileştirme Önerileri" bölümü olarak ekler; metin yoksa bölüm üretilmez.
namespace SDS.Application.Reports;

public static class ExamCommentarySection
{
    public const string Heading = "Değerlendirme ve İyileştirme Önerileri";
    private const string SheetName = "Değerlendirme Önerileri";
    private const int TextSpan = 20;

    public static ReportSection? Build(ExamCommentaryReport? commentary)
    {
        if (commentary is null || string.IsNullOrWhiteSpace(commentary.Text)) return null;
        var rows = commentary.Text
            .Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => (IReadOnlyList<ReportCell>)[ReportCells.Text(line)])
            .ToList();
        if (commentary.AiAssisted) rows.Add([ReportCells.Text(AiNote(commentary.Model))]);
        var table = new ReportTable(null, [new ReportColumn("Değerlendirme", 1, TextSpan)], rows, HasHeader: false);
        return new ReportSection(Heading, false, [table], SheetName);
    }

    public static string AiNote(string? model)
    {
        var name = string.IsNullOrWhiteSpace(model) ? "belirtilmemiş" : model.Trim();
        return $"Bu bölüm yapay zekâ (model: {name}) taslağı üzerinden öğretim elemanı tarafından onaylanmıştır.";
    }
}
