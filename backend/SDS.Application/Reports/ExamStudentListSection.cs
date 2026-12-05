// Sınav raporunun öğrenci x soru puan listesi sayfasını kurar.
namespace SDS.Application.Reports;

internal static class ExamStudentListSection
{
    private const int FixedColumnCount = 4;

    public static ReportSection Build(ExamReportInput input)
    {
        var measured = input.Analysis.Questions.ToDictionary(item => item.QuestionNumber);
        var earned = input.Responses.ToDictionary(
            item => item.Key,
            item => item.Value.ToDictionary(response => response.StudentId, response => response.Earned));
        var columns = new List<ReportColumn> { new("SN"), new("Öğrenci No", 2.6), new("Öğrenci Adı Soyadı", 5), new("Puan", 1.3) };
        columns.AddRange(input.Questions.Select(question => new ReportColumn($"S{question.Number}")));
        var averages = new List<ReportCell>
        {
            ReportCells.Blank(),
            ReportCells.Blank(),
            ReportCells.Text("Sorulara Göre Ort. Puanlar"),
            ReportCells.Number(input.Analysis.Summary.Average)
        };
        averages.AddRange(input.Questions.Select(question => ReportCells.Number(measured.GetValueOrDefault(question.Number)?.MeanPoints)));
        var rows = new List<IReadOnlyList<ReportCell>> { averages };
        var students = input.Analysis.Students
            .OrderByDescending(item => item.Score ?? -1)
            .ThenBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
        for (var index = 0; index < students.Count; index++)
        {
            var student = students[index];
            var cells = new List<ReportCell>
            {
                ReportCells.Number(index + 1),
                ReportCells.Text(student.StudentNumber),
                ReportCells.Text(student.StudentName),
                student.Score.HasValue ? ReportCells.Number(student.Score) : ReportCells.Text(student.Status)
            };
            cells.AddRange(input.Questions.Select(question => ReportCells.Number(
                earned.TryGetValue(question.Number, out var byStudent) && byStudent.TryGetValue(student.StudentId, out var points) ? points : null)));
            rows.Add(cells);
        }
        return new ReportSection("Liste", true, [new ReportTable("Öğrenci Soru Puanları", columns, rows, RepeatedColumns: FixedColumnCount)]);
    }
}
