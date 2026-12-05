// Ders bilgisi, sınavlar, öğrenme çıktıları, örnek kâğıtlar ve değerlendirmeyi tek MÜDEK dosyası modeline dönüştürür.
namespace SDS.Application.Reports;

public sealed record CourseFileExam(
    string ExamTypeName,
    DateOnly? ExamDate,
    int ParticipatingStudents,
    decimal? Average,
    decimal? PassRate,
    string? EvaluationNote,
    SamplePapersResponse Samples);

public sealed record CourseFileDocumentInput(
    ReportCourseInfo Course,
    DateOnly ReportDate,
    IReadOnlyList<CourseFileExam> Exams,
    CourseOutcomeReportResponse Outcomes,
    CourseEvaluationResponse Evaluation,
    bool Anonymous);

public static class CourseFileDocumentBuilder
{
    private const string NoPreviousTerm = "Bu dersin önceki dönemi bulunmuyor.";

    public static ReportModel Build(CourseFileDocumentInput input)
    {
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.CourseFile, input.Course),
            [
                new ReportSection("Ders Bilgileri", true, [ReportHeaderBuilder.CourseTable(input.Course, input.ReportDate)]),
                new ReportSection("Sınavlar", false, [ExamTable(input.Exams), NoteTable(input.Exams)]),
                new ReportSection("Öğrenme Çıktıları", false, CourseOutcomeDocumentBuilder.Tables(input.Outcomes)),
                new ReportSection("Örnek Kâğıtlar", false, SampleTables(input)),
                new ReportSection("Değerlendirme", false, EvaluationTables(input.Evaluation))
            ]);
    }

    private static ReportTable ExamTable(IReadOnlyList<CourseFileExam> exams)
    {
        var rows = exams
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.ExamTypeName),
                ReportCells.Text(ReportCells.Date(item.ExamDate)),
                ReportCells.Number(item.ParticipatingStudents),
                ReportCells.Number(item.Average),
                ReportCells.Percent(item.PassRate)
            ])
            .ToList();
        return new ReportTable(
            "Tamamlanmış Sınavlar",
            [
                new ReportColumn("Sınav", 2),
                new ReportColumn("Tarih", 1.5),
                new ReportColumn("Katılan"),
                new ReportColumn("Ortalama", 1.2),
                new ReportColumn("Geçme Oranı", 1.3)
            ],
            rows);
    }

    private static ReportTable NoteTable(IReadOnlyList<CourseFileExam> exams)
    {
        var rows = exams
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.ExamTypeName), ReportCells.Text(item.EvaluationNote)])
            .ToList();
        return new ReportTable("Sınav Değerlendirmeleri", [new ReportColumn("Sınav", 2), new ReportColumn("Değerlendirme", 6, 8)], rows);
    }

    private static IReadOnlyList<ReportTable> SampleTables(CourseFileDocumentInput input)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        string Label(SamplePaper paper)
        {
            if (!labels.TryGetValue(paper.StudentNumber, out var label))
            {
                label = ReportAnonymizer.Label(labels.Count + 1);
                labels.Add(paper.StudentNumber, label);
            }
            return label;
        }
        return input.Exams
            .SelectMany(item => SamplePaperDocumentBuilder.Tables(item.Samples, input.Anonymous ? Label : null))
            .ToList();
    }

    private static IReadOnlyList<ReportTable> EvaluationTables(CourseEvaluationResponse evaluation)
    {
        var previous = evaluation.Previous;
        var tables = new List<ReportTable>
        {
            TextTable("Dönem Değerlendirmesi", evaluation.Evaluation),
            TextTable("Alınan Önlemler", evaluation.Measures)
        };
        if (previous is null)
        {
            tables.Add(TextTable("Önceki Dönem", NoPreviousTerm));
            return tables;
        }
        tables.Add(TextTable($"Önceki Dönemde Alınan Önlemler ({previous.TermName})", previous.Measures));
        if (previous.Outcomes.Count > 0) tables.Add(ComparisonTable(evaluation.TermName, previous));
        return tables;
    }

    private static ReportTable TextTable(string title, string? text)
    {
        return new ReportTable(title, [new ReportColumn("Metin", 1, 10)], [[ReportCells.Text(text)]], HasHeader: false);
    }

    private static ReportTable ComparisonTable(string currentTermName, PreviousTermEvaluation previous)
    {
        var rows = previous.Outcomes
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(item.Code),
                ReportCells.Number(item.VersionNo),
                ReportCells.Text(item.Description),
                ReportCells.Percent(item.PreviousSuccessRate),
                ReportCells.Percent(item.CurrentSuccessRate)
            ])
            .ToList();
        return new ReportTable(
            "Öğrenme Çıktısı Karşılaştırması",
            [
                new ReportColumn("Çıktı", 1.5),
                new ReportColumn("Sürüm"),
                new ReportColumn("Tanım", 6, 4),
                new ReportColumn(previous.TermName, 1.8),
                new ReportColumn(currentTermName, 1.8)
            ],
            rows);
    }
}
