// Bölüm ve fakülte raporu yanıtlarını öğrenci kimliği içermeyen rapor modeline dönüştürür.
namespace SDS.Application.Reports;

public static class ManagementReportDocumentBuilder
{
    public static ReportModel BuildDepartment(DepartmentReportResponse report, DateOnly reportDate)
    {
        var info = ReportHeaderBuilder.Fields("Rapor Bilgileri",
        [
            ("Fakülte", ReportCells.Text(report.FacultyName)),
            ("Bölüm", ReportCells.Text(report.DepartmentName)),
            ("Dönem", ReportCells.Text(report.TermName)),
            ("Gönderilen Raporlar", ReportCells.Text($"{report.SubmittedCourseCount}/{report.TotalCourseCount} ders gönderildi")),
            ("Rapor Tarihi", ReportCells.Text(ReportCells.Date(reportDate)))
        ]);
        var header = ReportHeaderBuilder.BuildInstitution(ReportFormTemplate.DepartmentReport, report.FacultyName, report.DepartmentName);
        return new ReportModel(header, [new ReportSection("Bölüm Raporu", true, [info, CourseTable(report), TotalTable(report.Totals)])]);
    }

    public static ReportModel BuildFaculty(FacultyReportResponse report, DateOnly reportDate)
    {
        var info = ReportHeaderBuilder.Fields("Rapor Bilgileri",
        [
            ("Fakülte", ReportCells.Text(report.FacultyName)),
            ("Dönem", ReportCells.Text(report.TermName)),
            ("Gönderilen Raporlar", ReportCells.Text($"{report.SubmittedCourseCount}/{report.TotalCourseCount} ders gönderildi")),
            ("Rapor Tarihi", ReportCells.Text(ReportCells.Date(reportDate)))
        ]);
        var header = ReportHeaderBuilder.BuildInstitution(ReportFormTemplate.FacultyReport, report.FacultyName, null);
        return new ReportModel(header, [new ReportSection("Fakülte Raporu", true, [info, DepartmentTable(report), TotalTable(report.Totals)])]);
    }

    private static ReportTable CourseTable(DepartmentReportResponse report)
    {
        var rows = report.Courses
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.CourseCode),
                ReportCells.Text(item.CourseName),
                ReportCells.Number(item.StudentCount),
                ReportCells.Number(item.ParticipatingStudents),
                ReportCells.Number(item.Average),
                ReportCells.Percent(item.PassRate),
                ReportCells.Text(item.CompletionStatus),
                ReportCells.Text(item.IsFrozen ? "Sabitlenmiş" : "Sabitlenmemiş")
            ])
            .ToList();
        return new ReportTable(
            "Dersler",
            [
                new ReportColumn("Ders Kodu", 1.5),
                new ReportColumn("Ders Adı", 3),
                new ReportColumn("Öğrenci"),
                new ReportColumn("Değerlendirilen", 1.4),
                new ReportColumn("Ortalama", 1.2),
                new ReportColumn("Geçme Oranı", 1.3),
                new ReportColumn("Değerlendirme", 2.5),
                new ReportColumn("Sabitlenme", 1.5)
            ],
            rows);
    }

    private static ReportTable DepartmentTable(FacultyReportResponse report)
    {
        var rows = report.Departments
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.DepartmentName),
                ReportCells.Number(item.Totals.CourseCount),
                ReportCells.Number(item.Totals.CompletedCourseCount),
                ReportCells.Number(item.Totals.StudentCount),
                ReportCells.Number(item.Totals.ParticipatingStudents),
                ReportCells.Number(item.Totals.Average),
                ReportCells.Percent(item.Totals.PassRate)
            ])
            .ToList();
        return new ReportTable(
            "Bölümler",
            [
                new ReportColumn("Bölüm", 3),
                new ReportColumn("Ders"),
                new ReportColumn("Tamamlanan Ders", 1.5),
                new ReportColumn("Öğrenci Kaydı", 1.4),
                new ReportColumn("Değerlendirilen", 1.4),
                new ReportColumn("Ortalama", 1.2),
                new ReportColumn("Geçme Oranı", 1.3)
            ],
            rows);
    }

    private static ReportTable TotalTable(ReportTotals totals)
    {
        return ReportHeaderBuilder.Fields("Toplam",
        [
            ("Ders Sayısı", ReportCells.Number(totals.CourseCount)),
            ("Değerlendirmesi Tamamlanan Ders", ReportCells.Number(totals.CompletedCourseCount)),
            ("Öğrenci Kaydı", ReportCells.Number(totals.StudentCount)),
            ("Değerlendirilen", ReportCells.Number(totals.ParticipatingStudents)),
            ("Ortalama", ReportCells.Number(totals.Average)),
            ("Geçen", ReportCells.Number(totals.PassedCount)),
            ("Geçme Oranı", ReportCells.Percent(totals.PassRate))
        ]);
    }
}
