// İşlem kayıtları dışa aktarımını yatay A4 tablo olarak rapor modeline dönüştürür.
using System.Globalization;
using SDS.Application.Audit;

namespace SDS.Application.Reports;

public static class AuditExportDocumentBuilder
{
    public const string Title = "İşlem Kayıtları";

    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static ReportModel Build(AuditExportInput input)
    {
        var header = new ReportHeader([Title], []);
        var info = ReportHeaderBuilder.Fields("Rapor Bilgileri",
        [
            ("Filtreler", ReportCells.Text(input.FilterSummary)),
            ("Oluşturma Tarihi", ReportCells.Text(FormatDateTime(input.GeneratedAtUtc))),
            ("Oluşturan", ReportCells.Text(input.GeneratedBy))
        ]);
        var sections = new List<ReportSection>();
        if (input.TotalCount > input.Rows.Count)
        {
            var note = $"İlk {AuditExportLimits.MaxRows} kayıt gösterilmektedir, filtreyi daraltın.";
            sections.Add(new ReportSection(note, false, []));
        }
        sections.Add(new ReportSection(Title, true, [info, EntryTable(input.Rows)]));
        return new ReportModel(header, sections);
    }

    public static string FormatDateTime(DateTime utc)
    {
        var local = DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(TurkeyOffset);
        return local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    private static ReportTable EntryTable(IReadOnlyList<AuditExportRow> rows)
    {
        var lines = rows
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(FormatDateTime(item.CreatedAt)),
                ReportCells.Text(item.ActorName),
                ReportCells.Text(AuditLabels.Action(item.Action)),
                ReportCells.Text(AuditLabels.TargetType(item.TargetType)),
                ReportCells.Text(CourseText(item)),
                ReportCells.Text(item.OldValue),
                ReportCells.Text(item.NewValue),
                ReportCells.Text(item.Reason)
            ])
            .ToList();
        return new ReportTable(
            null,
            [
                new ReportColumn("Tarih/Saat", 1.4),
                new ReportColumn("Kullanıcı", 1.6),
                new ReportColumn("İşlem", 2),
                new ReportColumn("Kayıt türü", 1.5),
                new ReportColumn("Ders", 2),
                new ReportColumn("Eski değer", 2.5),
                new ReportColumn("Yeni değer", 2.5),
                new ReportColumn("Gerekçe", 2.5)
            ],
            lines);
    }

    private static string? CourseText(AuditExportRow item)
    {
        if (item.CourseCode is null) return null;
        return item.CourseName is null ? item.CourseCode : $"{item.CourseCode} · {item.CourseName}";
    }
}
