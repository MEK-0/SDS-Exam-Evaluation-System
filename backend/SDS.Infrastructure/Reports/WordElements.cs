// Word raporunun paragraf, tablo ve sayfa öğelerini şema sırasına uygun üretir.
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

internal static class WordElements
{
    private const uint PageWidth = 16838;
    private const uint PageHeight = 11906;
    private const int PageMargin = 480;
    private const int TableWidth = 15878;

    public static Paragraph Paragraph(string text, bool bold, int halfPoints, JustificationValues justification, bool keepWithNext = false)
    {
        var properties = new ParagraphProperties();
        if (keepWithNext) properties.Append(new KeepNext());
        properties.Append(new SpacingBetweenLines { After = "40" }, new Justification { Val = justification });
        return new Paragraph(properties, Run(text, bold, halfPoints));
    }

    public static Table Table(ReportTable source)
    {
        var total = source.Columns.Sum(item => item.Width);
        var widths = source.Columns.Select(item => (int)(TableWidth * item.Width / total)).ToList();
        var halfPoints = source.Columns.Count > 14 ? 12 : 16;
        var table = new Table(
            new TableProperties(
                new TableWidth { Width = TableWidth.ToString(), Type = TableWidthUnitValues.Dxa },
                new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4 },
                    new LeftBorder { Val = BorderValues.Single, Size = 4 },
                    new BottomBorder { Val = BorderValues.Single, Size = 4 },
                    new RightBorder { Val = BorderValues.Single, Size = 4 },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 },
                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 }),
                new TableLayout { Type = TableLayoutValues.Fixed }),
            new TableGrid(widths.Select(width => new GridColumn { Width = width.ToString() })));
        if (source.HasHeader)
        {
            var header = Row(source.Columns.Select(item => item.Header).ToList(), widths, true, halfPoints);
            header.PrependChild(new TableRowProperties(new TableHeader()));
            table.Append(header);
        }
        foreach (var row in source.Rows) table.Append(Row(row.Select(item => item.Text).ToList(), widths, false, halfPoints));
        return table;
    }

    public static SectionProperties LandscapePage()
    {
        return new SectionProperties(
            new PageSize { Width = PageWidth, Height = PageHeight, Orient = PageOrientationValues.Landscape },
            new PageMargin { Top = PageMargin, Right = PageMargin, Bottom = PageMargin, Left = PageMargin });
    }

    private static TableRow Row(IReadOnlyList<string> values, IReadOnlyList<int> widths, bool bold, int halfPoints)
    {
        var row = new TableRow();
        for (var index = 0; index < values.Count; index++)
        {
            row.Append(new TableCell(
                new TableCellProperties(new TableCellWidth { Width = widths[index].ToString(), Type = TableWidthUnitValues.Dxa }),
                new Paragraph(Run(values[index], bold, halfPoints))));
        }
        return row;
    }

    private static Run Run(string text, bool bold, int halfPoints)
    {
        var properties = new RunProperties();
        if (bold) properties.Append(new Bold());
        properties.Append(new FontSize { Val = halfPoints.ToString() });
        var run = new Run(properties);
        var lines = text.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0) run.Append(new Break());
            run.Append(new Text(lines[index]) { Space = SpaceProcessingModeValues.Preserve });
        }
        return run;
    }
}
