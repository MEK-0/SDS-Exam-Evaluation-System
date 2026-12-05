// Rapor modelini gömülü Lato yazı tipiyle yatay A4 PDF dosyasına yazar.
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

internal static class PdfReportRenderer
{
    private const string FontName = "Lato";
    private const float PageMargin = 24;
    private const float BodySize = 8;
    private const float CompactSize = 7;
    private const int CompactColumnCount = 14;
    private const float TitleReserve = 70;

    static PdfReportRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
    }

    public static byte[] Render(ReportModel model)
    {
        try
        {
            return Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(PageMargin);
                page.DefaultTextStyle(style => style.FontFamily(FontName).FontSize(BodySize).DisableFontFeature(FontFeatures.StandardLigatures));
                page.Content().Column(column => WriteContent(column, model));
                page.Footer().AlignRight().Text(text =>
                {
                    text.Span("Sayfa ");
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            })).GeneratePdf();
        }
        catch (DocumentDrawingException exception) when (exception.Message.Contains("glyph", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Rapordaki bir metin PDF yazı tipinde bulunmayan karakter içeriyor. Excel veya Word biçimini kullanın ya da metni düzeltin.", exception);
        }
    }

    private static void WriteContent(ColumnDescriptor column, ReportModel model)
    {
        column.Spacing(6);
        foreach (var line in model.Header.TitleLines) column.Item().AlignCenter().Text(line).Bold().FontSize(11);
        if (model.Header.DocumentFields.Count > 0)
        {
            var fields = string.Join("    ", model.Header.DocumentFields.Select(item => $"{item.Label}: {item.Value}"));
            column.Item().AlignRight().Text(fields);
        }
        column.Item().LineHorizontal(1);
        foreach (var section in model.Sections)
        {
            column.Item().PaddingTop(4).Text(section.Name).Bold().FontSize(11);
            foreach (var table in section.Tables)
            {
                if (table.Title is not null) column.Item().EnsureSpace(TitleReserve).Element(container => WriteTitledTable(container, table));
                else foreach (var part in ReportTableSplitter.Split(table)) column.Item().Element(container => WriteTable(container, part));
            }
        }
    }

    private static void WriteTitledTable(IContainer container, ReportTable table)
    {
        container.Column(column =>
        {
            column.Spacing(4);
            column.Item().Text(table.Title).Bold().FontSize(9);
            foreach (var part in ReportTableSplitter.Split(table)) column.Item().Element(item => WriteTable(item, part));
        });
    }

    private static void WriteTable(IContainer container, ReportTable table)
    {
        var size = table.Columns.Count > CompactColumnCount ? CompactSize : BodySize;
        container.Table(descriptor =>
        {
            descriptor.ColumnsDefinition(columns =>
            {
                foreach (var column in table.Columns) columns.RelativeColumn((float)column.Width);
            });
            if (table.HasHeader)
            {
                descriptor.Header(header =>
                {
                    foreach (var column in table.Columns) Frame(header.Cell()).Background(Colors.Grey.Lighten2).Text(column.Header).Bold().FontSize(size);
                });
            }
            foreach (var row in table.Rows)
            {
                foreach (var cell in row) Frame(descriptor.Cell()).Text(cell.Text).FontSize(size);
            }
        });
    }

    private static IContainer Frame(IContainer container)
    {
        return container.Border(0.5f).BorderColor(Colors.Grey.Medium).Padding(1.5f);
    }
}
