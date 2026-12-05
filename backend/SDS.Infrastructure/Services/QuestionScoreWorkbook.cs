// Soru bazlı puan şablonunu üretir ve doldurulan XLSX dosyasındaki hücreleri okur.
using System.Globalization;
using ClosedXML.Excel;

namespace SDS.Infrastructure.Services;

internal sealed record QuestionScoreCell(int QuestionNumber, decimal? Points, bool IsInvalid);

internal sealed record QuestionScoreFileRow(int RowNumber, string StudentNumber, IReadOnlyList<QuestionScoreCell> Cells);

internal sealed record QuestionScoreTemplateRow(string StudentNumber, IReadOnlyList<decimal?> Scores);

internal static class QuestionScoreWorkbook
{
    private const string NumberHeader = "Öğrenci No";

    public static byte[] CreateTemplate(IReadOnlyList<int> questionNumbers, IReadOnlyCollection<QuestionScoreTemplateRow> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Soru Puanları");
        sheet.Cell(1, 1).Value = NumberHeader;
        for (var index = 0; index < questionNumbers.Count; index++) sheet.Cell(1, index + 2).Value = $"S{questionNumbers[index]}";
        var rowNumber = 1;
        foreach (var row in rows)
        {
            rowNumber++;
            sheet.Cell(rowNumber, 1).SetValue(row.StudentNumber).Style.NumberFormat.Format = "@";
            for (var index = 0; index < row.Scores.Count; index++)
            {
                if (row.Scores[index] is { } score) sheet.Cell(rowNumber, index + 2).Value = score;
            }
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        sheet.Column(1).Width = 18;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static IReadOnlyList<QuestionScoreFileRow> Read(Stream content, string fileName, IReadOnlyList<int> questionNumbers)
    {
        try
        {
            using var workbook = new XLWorkbook(content);
            var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new ArgumentException("XLSX dosyasında çalışma sayfası bulunamadı.");
            var range = sheet.RangeUsed() ?? throw new ArgumentException("Not dosyası boş.");
            var headerRow = range.FirstRow().RowNumber();
            var headers = sheet.Row(headerRow).CellsUsed()
                .GroupBy(item => Normalize(item.GetFormattedString()))
                .ToDictionary(item => item.Key, item => item.First().Address.ColumnNumber);
            var numberColumn = headers.FirstOrDefault(item => item.Key is "öğrencino" or "ogrencino" or "öğrencinumarası" or "ogrencinumarasi").Value;
            if (numberColumn == 0) throw new ArgumentException("Dosyada \"Öğrenci No\" sütunu bulunamadı. Soru puanı şablonunu indirip kullanın.");
            var questionColumns = new List<int>();
            foreach (var number in questionNumbers)
            {
                if (!headers.TryGetValue($"s{number}", out var column)) throw new ArgumentException($"Dosyada S{number} sütunu bulunamadı. Soru puanı şablonunu indirip kullanın.");
                questionColumns.Add(column);
            }
            var rows = new List<QuestionScoreFileRow>();
            for (var row = headerRow + 1; row <= range.LastRow().RowNumber(); row++)
            {
                var studentNumber = sheet.Cell(row, numberColumn).GetFormattedString().Trim();
                var cells = questionColumns.Select((column, index) => ReadCell(sheet.Cell(row, column), questionNumbers[index])).ToList();
                if (studentNumber.Length == 0 && cells.All(item => item.Points is null && !item.IsInvalid)) continue;
                rows.Add(new QuestionScoreFileRow(row, studentNumber, cells));
            }
            return rows;
        }
        catch (ArgumentException) { throw; }
        catch (Exception exception) { throw new ArgumentException($"{Path.GetFileName(fileName)} geçerli bir soru puanı dosyası olarak okunamadı.", exception); }
    }

    private static QuestionScoreCell ReadCell(IXLCell cell, int questionNumber)
    {
        if (cell.DataType == XLDataType.Number)
        {
            var value = cell.GetDouble();
            return Math.Abs(value) > 1_000_000 ? new QuestionScoreCell(questionNumber, null, true) : new QuestionScoreCell(questionNumber, (decimal)value, false);
        }
        var text = cell.GetFormattedString().Trim();
        if (text.Length == 0) return new QuestionScoreCell(questionNumber, null, false);
        return decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            ? new QuestionScoreCell(questionNumber, parsed, false)
            : new QuestionScoreCell(questionNumber, null, true);
    }

    private static string Normalize(string value) => value.Trim().Replace("İ", "i").ToLowerInvariant().Replace(" ", string.Empty).Replace("_", string.Empty);
}
