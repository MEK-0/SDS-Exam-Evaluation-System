// Excel, PDF ve Word çıktılarının ortak olarak okuduğu rapor modelini tanımlar.
namespace SDS.Application.Reports;

public enum ReportCellKind
{
    Text,
    Number,
    Percent
}

public sealed record ReportCell(string Text, decimal? Number = null, ReportCellKind Kind = ReportCellKind.Text);

public sealed record ReportColumn(string Header, double Width = 1, int Span = 1);

public sealed record ReportTable(
    string? Title,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyList<ReportCell>> Rows,
    bool HasHeader = true,
    int RepeatedColumns = 1);

public sealed record ReportSection(string Name, bool ShowHeader, IReadOnlyList<ReportTable> Tables, string? SheetName = null);

public sealed record ReportField(string Label, string Value);

public sealed record ReportHeader(IReadOnlyList<string> TitleLines, IReadOnlyList<ReportField> DocumentFields);

public sealed record ReportModel(ReportHeader Header, IReadOnlyList<ReportSection> Sections);
