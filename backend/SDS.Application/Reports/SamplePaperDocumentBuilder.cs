// Örnek kâğıt yanıtını rapor modeline dönüştürür; kimliksiz seçenekte numara ve ad yerine etiket yazar.
namespace SDS.Application.Reports;

public sealed record SamplePaperDocumentInput(ReportCourseInfo Course, DateOnly ReportDate, SamplePapersResponse Samples, bool Anonymous);

public static class SamplePaperDocumentBuilder
{
    public static ReportModel Build(SamplePaperDocumentInput input)
    {
        var samples = input.Samples;
        var info = ReportHeaderBuilder.CourseTable(
            input.Course,
            input.ReportDate,
            ("Sınav Türü", ReportCells.Text(samples.ExamTypeName)),
            ("Sınav Tarihi", ReportCells.Text(ReportCells.Date(samples.ExamDate))));
        var order = 0;
        var tables = new List<ReportTable> { info };
        tables.AddRange(Tables(samples, input.Anonymous ? _ => ReportAnonymizer.Label(++order) : null));
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.SamplePapers, input.Course),
            [new ReportSection("Örnek Kâğıtlar", true, tables)]);
    }

    public static IReadOnlyList<ReportTable> Tables(SamplePapersResponse samples, Func<SamplePaper, string>? label)
    {
        var tables = new List<ReportTable>();
        foreach (var paper in samples.Papers)
        {
            tables.Add(PaperTable(samples, paper, label));
            if (paper.Answers.Count > 0) tables.Add(AnswerTable(paper));
        }
        if (samples.Message is not null)
        {
            tables.Add(ReportHeaderBuilder.Fields($"{samples.ExamTypeName} Örnek Kâğıtları", [("Bilgi", ReportCells.Text(samples.Message))]));
        }
        return tables;
    }

    private static ReportTable PaperTable(SamplePapersResponse samples, SamplePaper paper, Func<SamplePaper, string>? label)
    {
        var rows = new List<(string Label, ReportCell Value)>();
        if (label is not null)
        {
            rows.Add(("Öğrenci", ReportCells.Text(label(paper))));
        }
        else
        {
            rows.Add(("Öğrenci No", ReportCells.Text(paper.StudentNumber)));
            rows.Add(("Ad Soyad", ReportCells.Text(paper.StudentName)));
        }
        rows.Add(("Kitapçık", ReportCells.Text(paper.BookletCode)));
        rows.Add(("Nihai Not", ReportCells.Number(paper.Score)));
        return ReportHeaderBuilder.Fields($"{samples.ExamTypeName} - {paper.Level}", rows);
    }

    private static ReportTable AnswerTable(SamplePaper paper)
    {
        var rows = paper.Answers
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Number(item.QuestionNumber),
                ReportCells.Text(item.StudentAnswer),
                ReportCells.Text(item.CorrectAnswer),
                ReportCells.Number(item.Points),
                ReportCells.Number(item.MaximumPoints),
                item.Note is null ? ReportCells.Blank() : ReportCells.Text(item.Note)
            ])
            .ToList();
        return new ReportTable(
            null,
            [
                new ReportColumn("Soru"),
                new ReportColumn("Öğrenci Cevabı", 1.5),
                new ReportColumn("Doğru Cevap", 1.5),
                new ReportColumn("Puan"),
                new ReportColumn("Azami Puan", 1.3),
                new ReportColumn("Açıklama", 2)
            ],
            rows);
    }
}
