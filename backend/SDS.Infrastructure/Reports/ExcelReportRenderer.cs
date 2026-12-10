// Rapor modelini bölüm başına bir sayfa olacak şekilde Excel dosyasına yazar.
using ClosedXML.Excel;
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

internal static class ExcelReportRenderer
{
    private const double MaximumColumnWidth = 60;
    private const int MaximumTitleSpan = 12;
    private const string FormulaLeaders = "=+-@";

    public static byte[] Render(ReportModel model)
    {
        using var workbook = new XLWorkbook();
        foreach (var section in model.Sections) WriteSection(workbook.Worksheets.Add(section.SheetName ?? section.Name), model.Header, section);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteSection(IXLWorksheet sheet, ReportHeader header, ReportSection section)
    {
        var row = section.ShowHeader ? WriteHeader(sheet, header, section) : 1;
        var frozenRows = 0;
        var wrapped = new List<IXLRange>();
        foreach (var table in section.Tables)
        {
            if (table.Title is not null)
            {
                var title = sheet.Cell(row, 1);
                WriteText(title, table.Title);
                title.Style.Font.Bold = true;
                row++;
            }
            if (table.HasHeader)
            {
                WriteRow(sheet, row, table, table.Columns.Select(item => new ReportCell(item.Header)).ToList(), wrapped);
                sheet.Row(row).Style.Font.Bold = true;
                if (!section.ShowHeader && frozenRows == 0) frozenRows = row;
                row++;
            }
            foreach (var cells in table.Rows)
            {
                WriteRow(sheet, row, table, cells, wrapped);
                row++;
            }
            row++;
        }
        sheet.Columns().AdjustToContents();
        foreach (var column in sheet.ColumnsUsed().Where(item => item.Width > MaximumColumnWidth)) column.Width = MaximumColumnWidth;
        foreach (var range in wrapped) range.Style.Alignment.WrapText = true;
        if (frozenRows > 0) sheet.SheetView.FreezeRows(frozenRows);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.FitToPages(1, 0);
    }

    private static int WriteHeader(IXLWorksheet sheet, ReportHeader header, ReportSection section)
    {
        var span = Math.Clamp(section.Tables.Max(item => item.Columns.Sum(column => column.Span)), 2, MaximumTitleSpan);
        var row = 1;
        foreach (var line in header.TitleLines)
        {
            var range = sheet.Range(row, 1, row, span).Merge();
            WriteText(range.FirstCell(), line);
            range.Style.Font.Bold = true;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            row++;
        }
        foreach (var field in header.DocumentFields)
        {
            WriteText(sheet.Cell(row, 1), $"{field.Label}:");
            WriteText(sheet.Cell(row, 2), field.Value);
            row++;
        }
        return row + 1;
    }

    private static void WriteRow(IXLWorksheet sheet, int row, ReportTable table, IReadOnlyList<ReportCell> cells, List<IXLRange> wrapped)
    {
        var column = 1;
        for (var index = 0; index < cells.Count; index++)
        {
            var span = table.Columns[index].Span;
            var target = sheet.Cell(row, column);
            Write(target, cells[index]);
            if (span > 1)
            {
                var range = sheet.Range(row, column, row, column + span - 1).Merge();
                range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                wrapped.Add(range);
            }
            else
            {
                target.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            }
            column += span;
        }
    }

    private static void Write(IXLCell target, ReportCell cell)
    {
        if (cell.Number is not { } number)
        {
            if (cell.Text.Length > 0) WriteText(target, cell.Text);
            return;
        }
        if (cell.Kind == ReportCellKind.Percent)
        {
            target.Value = number / 100m;
            target.Style.NumberFormat.Format = "0.00%";
            return;
        }
        target.Value = number;
    }

    private static void WriteText(IXLCell target, string text)
    {
        target.SetValue(text);
        target.Style.NumberFormat.Format = "@";
        if (text.Length > 0 && FormulaLeaders.Contains(text[0])) target.Style.IncludeQuotePrefix = true;
    }
}
