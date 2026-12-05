// Öğrenci raporu yanıtını rapor modeline dönüştürür; kimliksiz seçenekte numara ve ad yerine etiket yazar.
namespace SDS.Application.Reports;

public sealed record StudentDocumentInput(ReportCourseInfo Course, DateOnly ReportDate, StudentReportResponse Report, bool Anonymous);

public static class StudentReportDocumentBuilder
{
    public static ReportModel Build(StudentDocumentInput input)
    {
        var report = input.Report;
        var tables = new List<ReportTable>
        {
            ReportHeaderBuilder.CourseTable(input.Course, input.ReportDate),
            IdentityTable(input),
            ExamTable(report),
            TermTable(report)
        };
        if (report.Outcomes.Count > 0) tables.Add(OutcomeTable(report));
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.StudentReport, input.Course),
            [new ReportSection("Öğrenci Raporu", true, tables)]);
    }

    private static ReportTable IdentityTable(StudentDocumentInput input)
    {
        IReadOnlyList<(string Label, ReportCell Value)> rows = input.Anonymous
            ? [("Öğrenci", ReportCells.Text(ReportAnonymizer.Label(1)))]
            :
            [
                ("Öğrenci No", ReportCells.Text(input.Report.StudentNumber)),
                ("Ad Soyad", ReportCells.Text(input.Report.StudentName))
            ];
        return ReportHeaderBuilder.Fields("Öğrenci Bilgileri", rows);
    }

    private static ReportTable ExamTable(StudentReportResponse report)
    {
        var rows = report.Exams
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.ExamTypeName),
                ReportCells.Text(ReportCells.Date(item.ExamDate)),
                ReportCells.Text(item.Status),
                ReportCells.Number(item.Score)
            ])
            .ToList();
        return new ReportTable("Sınav Puanları", [new ReportColumn("Sınav", 2), new ReportColumn("Tarih", 1.5), new ReportColumn("Durum", 2), new ReportColumn("Puan")], rows);
    }

    private static ReportTable TermTable(StudentReportResponse report)
    {
        var rows = report.Components
            .Select(item => ($"{item.ComponentName} (%{ReportCells.Format(item.Weight)})", ReportCells.Number(item.Score)))
            .ToList();
        if (report.Term is not null)
        {
            rows.Add(("Dönem Notu", ReportCells.Number(report.Term.WeightedScore)));
            rows.Add(("Harf Notu", ReportCells.Text(report.Term.LetterGrade)));
            rows.Add(("Durum", ReportCells.Text(report.Term.Status)));
        }
        if (report.TermMessage is not null) rows.Add(("Bilgi", ReportCells.Text(report.TermMessage)));
        if (report.FreezeNotice is not null) rows.Add(("Sabitleme Durumu", ReportCells.Text(report.FreezeNotice)));
        return ReportHeaderBuilder.Fields("Dönem Sonucu", rows);
    }

    private static ReportTable OutcomeTable(StudentReportResponse report)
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
            "Öğrenme Çıktısı Başarıları",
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
}
