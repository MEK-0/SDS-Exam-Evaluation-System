// Dönem karşılaştırma yanıtını rapor modeline dönüştürür.
using SDS.Application.Analysis;
using SDS.Application.TermComparison;

namespace SDS.Application.Reports;

public sealed record TermComparisonDocumentInput(string FacultyName, DateOnly ReportDate, TermComparisonResponse Comparison);

public static class TermComparisonDocumentBuilder
{
    public const string NoData = "Veri yok";

    public static ReportModel Build(TermComparisonDocumentInput input)
    {
        var comparison = input.Comparison;
        var course = new ReportCourseInfo(input.FacultyName, comparison.DepartmentName, comparison.CourseCode, comparison.CourseName, string.Empty, string.Empty, []);
        var tables = new List<ReportTable> { CourseTable(input), TermTable(comparison) };
        if (comparison.Outcomes.Count > 0)
        {
            tables.Add(OutcomeTable(comparison));
            tables.Add(DefinitionTable(comparison));
        }
        if (comparison.DefinitionChanges.Count > 0) tables.Add(ChangeTable(comparison));
        if (comparison.Terms.Any(item => item.Note is not null)) tables.Add(NoteTable(comparison));
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.TermComparison, course),
            [new ReportSection("Dönem Karşılaştırması", true, tables)]);
    }

    private static ReportTable CourseTable(TermComparisonDocumentInput input)
    {
        var comparison = input.Comparison;
        var rows = new List<(string Label, ReportCell Value)>
        {
            ("Fakülte", ReportCells.Text(input.FacultyName)),
            ("Bölüm", ReportCells.Text(comparison.DepartmentName)),
            ("Ders Kodu", ReportCells.Text(comparison.CourseCode)),
            ("Ders Adı", ReportCells.Text(comparison.CourseName)),
            ("Rapor Tarihi", ReportCells.Text(ReportCells.Date(input.ReportDate)))
        };
        if (comparison.Message is not null) rows.Add(("Bilgi", ReportCells.Text(comparison.Message)));
        return ReportHeaderBuilder.Fields("Ders Bilgileri", rows);
    }

    private static ReportTable TermTable(TermComparisonResponse comparison)
    {
        var rows = comparison.Terms
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.TermName),
                ReportCells.Number(item.ParticipatingStudents),
                ReportCells.Number(item.Average),
                ReportCells.Percent(item.PassRate),
                ReportCells.Text(item.IsFrozen ? "Sabitlenmiş" : "Sabitlenmemiş"),
                ReportCells.Text(VersionText(item)),
                ReportCells.Text(item.HasData ? "Veri var" : NoData)
            ])
            .ToList();
        return new ReportTable(
            "Dönemler",
            [
                new ReportColumn("Dönem", 2.5),
                new ReportColumn("Katılan"),
                new ReportColumn("Ortalama"),
                new ReportColumn("Geçme Oranı", 1.3),
                new ReportColumn("Sabitlenme", 1.5),
                new ReportColumn("ÖÇ Sürümü", 1.8),
                new ReportColumn("Durum", 1.2)
            ],
            rows);
    }

    private static ReportTable OutcomeTable(TermComparisonResponse comparison)
    {
        var columns = new List<ReportColumn> { new("Çıktı", 1.5), new("Sürüm") };
        columns.AddRange(comparison.Terms.Select(item => new ReportColumn(item.TermName, 1.5)));
        var rows = comparison.Outcomes
            .Select(outcome =>
            {
                var cells = new List<ReportCell> { ReportCells.Text(outcome.Code), ReportCells.Number(outcome.VersionNo) };
                cells.AddRange(comparison.Terms.Select(term => OutcomeCell(term, outcome.OutcomeId)));
                return (IReadOnlyList<ReportCell>)cells;
            })
            .ToList();
        return new ReportTable("Öğrenme Çıktısı Başarıları", columns, rows, RepeatedColumns: 2);
    }

    private static ReportCell OutcomeCell(TermComparisonRow term, Guid outcomeId)
    {
        if (!term.HasData) return ReportCells.Text(NoData);
        var value = term.Outcomes.FirstOrDefault(item => item.OutcomeId == outcomeId);
        if (value is null) return ReportCells.Text(null);
        return value.SuccessRate.HasValue ? ReportCells.Percent(value.SuccessRate) : ReportCells.Text(OutcomeBreakdownCalculator.NotMeasured);
    }

    private static ReportTable DefinitionTable(TermComparisonResponse comparison)
    {
        var rows = comparison.Outcomes
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.Code), ReportCells.Number(item.VersionNo), ReportCells.Text(item.Description)])
            .ToList();
        return new ReportTable("Öğrenme Çıktısı Tanımları", [new ReportColumn("Çıktı", 1.5), new ReportColumn("Sürüm"), new ReportColumn("Tanım", 6, 6)], rows);
    }

    private static ReportTable ChangeTable(TermComparisonResponse comparison)
    {
        var rows = comparison.DefinitionChanges
            .SelectMany(change => change.Versions.Select(version => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(change.Code),
                ReportCells.Number(version.VersionNo),
                ReportCells.Text(version.Description ?? "Bu sürümde yok")
            ]))
            .ToList();
        return new ReportTable("Değişen Tanımlar", [new ReportColumn("Çıktı", 1.5), new ReportColumn("Sürüm"), new ReportColumn("Tanım", 6, 6)], rows);
    }

    private static ReportTable NoteTable(TermComparisonResponse comparison)
    {
        var rows = comparison.Terms
            .Where(item => item.Note is not null)
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.TermName), ReportCells.Text(item.Note)])
            .ToList();
        return new ReportTable("Dönem Notları", [new ReportColumn("Dönem", 2), new ReportColumn("Açıklama", 6, 8)], rows);
    }

    private static string? VersionText(TermComparisonRow row)
    {
        if (row.OutcomeVersionNos.Count == 0) return null;
        var versions = string.Join(", ", row.OutcomeVersionNos);
        return row.OutcomeVersionChanged ? $"{versions} (değişti)" : versions;
    }
}
