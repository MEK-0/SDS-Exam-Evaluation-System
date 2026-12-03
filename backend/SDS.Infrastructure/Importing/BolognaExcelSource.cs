// "Dersler" ve "Ciktilar" sayfalı Excel dosyasını okur ve boş şablonunu üretir.
using System.Globalization;
using ClosedXML.Excel;
using SDS.Application.Bologna;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Importing;

public sealed class BolognaExcelSource(Stream content, string? programId = null) : IBolognaSource
{
    public const string CourseSheet = "Dersler";
    public const string OutcomeSheet = "Ciktilar";

    private static readonly string[] CourseHeaders = ["Kod", "Ad", "Yarıyıl", "Mevsim", "AKTS", "Kredi", "Tür", "Koordinatör Kullanıcı Adı", "Koordinatör Ad Soyad"];
    private static readonly string[] OutcomeHeaders = ["Ders Kodu", "ÖÇ Kodu", "Açıklama"];

    public LearningOutcomeSource Kind => LearningOutcomeSource.Excel;

    public Task<BolognaCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        using var workbook = Open();
        var courses = Sheet(workbook, CourseSheet, CourseHeaders);
        var outcomes = Sheet(workbook, OutcomeSheet, OutcomeHeaders);
        var builder = new BolognaCatalogBuilder();
        foreach (var row in courses.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadCourse(builder, courses, row);
        }
        foreach (var row in outcomes.Rows)
        {
            var location = $"{OutcomeSheet} satır {row.RowNumber()}";
            builder.AddOutcome(location, outcomes.Value(row, "Ders Kodu"), outcomes.Value(row, "ÖÇ Kodu"), outcomes.Value(row, "Açıklama"));
        }
        return Task.FromResult(builder.Build(DateTime.UtcNow, programId, null));
    }

    public static byte[] CreateTemplate()
    {
        using var workbook = new XLWorkbook();
        foreach (var (name, headers) in new[] { (CourseSheet, CourseHeaders), (OutcomeSheet, OutcomeHeaders) })
        {
            var sheet = workbook.Worksheets.Add(name);
            for (var column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Column(1).Style.NumberFormat.Format = "@";
            sheet.SheetView.FreezeRows(1);
            sheet.Columns(1, headers.Length).Width = 24;
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void ReadCourse(BolognaCatalogBuilder builder, SheetData sheet, IXLRow row)
    {
        var location = $"{CourseSheet} satır {row.RowNumber()}";
        var semester = Number(builder, location, "Yarıyıl", sheet.Value(row, "Yarıyıl"));
        var season = sheet.Value(row, "Mevsim");
        var type = sheet.Value(row, "Tür");
        if (season.Length > 0 && BolognaCatalogBuilder.ParseSeason(season) is null) builder.AddError(location, "Mevsim \"Güz\" veya \"Bahar\" olmalıdır.");
        if (type.Length > 0 && BolognaCatalogBuilder.ParseType(type) is null) builder.AddError(location, "Tür \"Zorunlu\" veya \"Seçmeli\" olmalıdır.");
        builder.AddCourse(location, new BolognaCourse(
            sheet.Value(row, "Kod"),
            sheet.Value(row, "Ad"),
            semester.HasValue ? (int)semester.Value : null,
            BolognaCatalogBuilder.ParseSeason(season),
            Number(builder, location, "AKTS", sheet.Value(row, "AKTS")),
            Number(builder, location, "Kredi", sheet.Value(row, "Kredi")),
            BolognaCatalogBuilder.ParseType(type),
            sheet.Value(row, "Koordinatör Kullanıcı Adı"),
            sheet.Value(row, "Koordinatör Ad Soyad"),
            null,
            []));
    }

    private XLWorkbook Open()
    {
        try
        {
            return new XLWorkbook(content);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new ImportValidationException(["Excel dosyası açılamadı; geçerli bir .xlsx dosyası yükleyin."]);
        }
    }

    private static SheetData Sheet(XLWorkbook workbook, string name, IReadOnlyCollection<string> headers)
    {
        if (!workbook.TryGetWorksheet(name, out var sheet)) throw new ImportValidationException([$"\"{name}\" sayfası bulunamadı."]);
        var columns = sheet.Row(1).CellsUsed().ToDictionary(cell => cell.GetString().Trim(), cell => cell.Address.ColumnNumber, StringComparer.OrdinalIgnoreCase);
        var missing = headers.Where(header => !columns.ContainsKey(header)).ToList();
        if (missing.Count > 0) throw new ImportValidationException([$"{name} satır 1: Eksik sütun: {string.Join(", ", missing)}."]);
        return new SheetData(columns, sheet.RowsUsed().Where(row => row.RowNumber() > 1).ToList());
    }

    private static decimal? Number(BolognaCatalogBuilder builder, string location, string label, string value)
    {
        if (value.Length == 0) return null;
        if (decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return number;
        builder.AddError(location, $"{label} sayı olmalıdır.");
        return null;
    }

    private sealed record SheetData(IReadOnlyDictionary<string, int> Columns, IReadOnlyList<IXLRow> Rows)
    {
        public string Value(IXLRow row, string header) => row.Cell(Columns[header]).Value.ToString(CultureInfo.InvariantCulture).Trim();
    }
}
