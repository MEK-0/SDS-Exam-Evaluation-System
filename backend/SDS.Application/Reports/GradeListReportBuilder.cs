// Not listesi raporunu not ekranının yanıtından rapor modeline dönüştürür.
using SDS.Application.Grades;
using SDS.Domain.Entities;

namespace SDS.Application.Reports;

public sealed record GradeListReportInput(
    ReportCourseInfo Course,
    string ExamTypeName,
    DateOnly? ExamDate,
    DateOnly ReportDate,
    GradesResponse Grades);

public static class GradeListReportBuilder
{
    public static ReportModel Build(GradeListReportInput input)
    {
        var info = ReportHeaderBuilder.CourseTable(
            input.Course,
            input.ReportDate,
            ("Sınav Türü", ReportCells.Text(input.ExamTypeName)),
            ("Sınav Tarihi", ReportCells.Text(ReportCells.Date(input.ExamDate))),
            ("Sınav Durumu", ReportCells.Text(input.Grades.IsFinalized ? "Tamamlandı" : "Taslak")));
        var columns = new List<ReportColumn>
        {
            new("Öğrenci No", 2.2),
            new("Ad Soyad", 4),
            new("Ham Puan", 1.3),
            new("100'lük", 1.3),
            new("Eklemeler", 1.3),
            new("Nihai Not", 1.3),
            new("Harf"),
            new("Durum", 2)
        };
        var rows = input.Grades.Rows
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.StudentNumber),
                ReportCells.Text(item.StudentName),
                ReportCells.Number(item.RawScore),
                ReportCells.Number(item.ScaledScore),
                ReportCells.Number(item.AdjustmentAmount),
                ReportCells.Number(item.AdjustedScore),
                ReportCells.Text(item.LetterGrade),
                ReportCells.Text(Status(item.Status))
            ])
            .ToList();
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.GradeList, input.Course),
            [new ReportSection("Not Listesi", true, [info, new ReportTable("Notlar", columns, rows)])]);
    }

    private static string Status(GradeStatus status)
    {
        return status switch
        {
            GradeStatus.Graded => "Notlandırıldı",
            GradeStatus.Absent => "Sınava girmedi",
            GradeStatus.Incomplete => "Eksik giriş",
            _ => "Not girilmedi"
        };
    }
}
