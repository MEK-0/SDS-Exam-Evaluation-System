// Ders bilgisinden başlık bloğunu ve rapor bilgi satırlarını oluşturur.
namespace SDS.Application.Reports;

public sealed record ReportCourseInfo(
    string FacultyName,
    string DepartmentName,
    string CourseCode,
    string CourseName,
    string AcademicYear,
    string TermName,
    IReadOnlyList<string> Instructors);

public static class ReportHeaderBuilder
{
    private const double LabelWidth = 1.2;
    private const double ValueWidth = 3;
    private const int ValueSpan = 10;

    public static ReportHeader Build(ReportFormDefinition form, ReportCourseInfo course)
    {
        var lines = new List<string>
        {
            ReportFormTemplate.Country,
            ReportFormTemplate.University,
            DepartmentLine(course.DepartmentName),
            ReportCells.Clean($"{course.CourseName} DERSİ"),
            form.FormName
        };
        var fields = new List<ReportField>();
        if (form.DocumentNumber is not null) fields.Add(new ReportField("Doküman No", form.DocumentNumber));
        if (form.RevisionDate is not null) fields.Add(new ReportField("Revizyon Tarihi", form.RevisionDate));
        if (form.RevisionNumber is not null) fields.Add(new ReportField("Revizyon No", form.RevisionNumber));
        return new ReportHeader(lines, fields);
    }

    public static ReportHeader BuildInstitution(ReportFormDefinition form, string facultyName, string? departmentName)
    {
        var lines = new List<string>
        {
            ReportFormTemplate.Country,
            ReportFormTemplate.University,
            ReportCells.Upper(ReportCells.Clean(facultyName.Trim()))
        };
        if (departmentName is not null) lines.Add(DepartmentLine(departmentName));
        lines.Add(form.FormName);
        return new ReportHeader(lines, []);
    }

    public static ReportTable CourseTable(ReportCourseInfo course, DateOnly reportDate, params (string Label, ReportCell Value)[] extra)
    {
        var rows = new List<(string Label, ReportCell Value)>
        {
            ("Fakülte", ReportCells.Text(course.FacultyName)),
            ("Bölüm", ReportCells.Text(course.DepartmentName)),
            ("Ders Kodu", ReportCells.Text(course.CourseCode)),
            ("Ders Adı", ReportCells.Text(course.CourseName)),
            ("Akademik Yıl", ReportCells.Text(course.AcademicYear)),
            ("Dönem", ReportCells.Text(course.TermName))
        };
        if (course.Instructors.Count > 0) rows.Add(("Öğretim Elemanı", ReportCells.Text(string.Join(", ", course.Instructors))));
        rows.AddRange(extra);
        rows.Add(("Rapor Tarihi", ReportCells.Text(ReportCells.Date(reportDate))));
        return Fields("Ders Bilgileri", rows);
    }

    public static ReportTable Fields(string title, IReadOnlyList<(string Label, ReportCell Value)> rows)
    {
        return new ReportTable(
            title,
            [new ReportColumn("Alan", LabelWidth), new ReportColumn("Değer", ValueWidth, ValueSpan)],
            rows.Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.Label), item.Value]).ToList(),
            HasHeader: false);
    }

    private static string DepartmentLine(string name)
    {
        var upper = ReportCells.Upper(ReportCells.Clean(name.Trim()));
        return upper.EndsWith("BÖLÜMÜ", StringComparison.Ordinal) ? upper : $"{upper} BÖLÜMÜ";
    }
}
