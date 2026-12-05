// Ders öğrenme çıktısı raporu yanıtını rapor modeline dönüştürür.
namespace SDS.Application.Reports;

public sealed record CourseOutcomeDocumentInput(ReportCourseInfo Course, DateOnly ReportDate, CourseOutcomeReportResponse Report);

public static class CourseOutcomeDocumentBuilder
{
    public static ReportModel Build(CourseOutcomeDocumentInput input)
    {
        var tables = new List<ReportTable> { ReportHeaderBuilder.CourseTable(input.Course, input.ReportDate) };
        tables.AddRange(Tables(input.Report));
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.OutcomeReport, input.Course),
            [new ReportSection("Öğrenme Çıktıları", true, tables)]);
    }

    public static IReadOnlyList<ReportTable> Tables(CourseOutcomeReportResponse report)
    {
        var tables = new List<ReportTable> { SummaryTable(report), QuestionTable(report) };
        if (report.Notice is not null)
        {
            tables.Add(new ReportTable(null, [new ReportColumn("Uyarı", 1, 8)], [[ReportCells.Text(report.Notice)]], HasHeader: false));
        }
        return tables;
    }

    private static ReportTable SummaryTable(CourseOutcomeReportResponse report)
    {
        var rows = report.Outcomes
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.Code),
                ReportCells.Number(item.VersionNo),
                ReportCells.Text(item.Description),
                ReportCells.Percent(item.SuccessRate),
                ReportCells.Number(item.EarnedPoints),
                ReportCells.Number(item.DistributedPoints),
                ReportCells.Text(item.Status)
            ])
            .ToList();
        return new ReportTable(
            $"Ders Öğrenme Çıktısı Başarıları (eşik %{ReportCells.Format(report.OutcomeSuccessThreshold)})",
            [
                new ReportColumn("Çıktı", 1.5),
                new ReportColumn("Sürüm"),
                new ReportColumn("Tanım", 6, 4),
                new ReportColumn("Başarı", 1.3),
                new ReportColumn("Alınan", 1.2),
                new ReportColumn("Dağıtılan", 1.3),
                new ReportColumn("Durum", 1.5)
            ],
            rows);
    }

    private static ReportTable QuestionTable(CourseOutcomeReportResponse report)
    {
        var rows = report.Outcomes
            .SelectMany(outcome => outcome.Questions.Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(outcome.Code),
                ReportCells.Text(item.ExamTypeName),
                ReportCells.Number(item.QuestionNumber),
                ReportCells.Number(item.Points),
                ReportCells.Percent(item.SharePercent),
                item.IsExcluded ? ReportCells.Text("İptal") : ReportCells.Percent(item.SuccessRate)
            ]))
            .ToList();
        return new ReportTable(
            "Ölçen Sorular",
            [
                new ReportColumn("Çıktı", 1.5),
                new ReportColumn("Sınav", 2),
                new ReportColumn("Soru"),
                new ReportColumn("Puan"),
                new ReportColumn("Pay"),
                new ReportColumn("Başarı", 1.3)
            ],
            rows);
    }
}
