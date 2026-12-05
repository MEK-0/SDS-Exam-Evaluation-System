// Sınav raporunun analiz sayfasını (bilgiler, aralıklar, çıktılar, matris ve soru satırları) kurar.
using SDS.Application.Analysis;

namespace SDS.Application.Reports;

internal static class ExamOverviewSection
{
    private const double MatrixLabelWidth = 4;
    private const int TextSpan = 20;
    private const string DifficultyLegend = "Zorluk derecesi: Çok Kolay: 1, Kolay: 2, Orta: 3, Zor: 4, Çok Zor: 5";

    public static ReportSection Build(ExamReportInput input)
    {
        var analysis = input.Analysis;
        var tables = new List<ReportTable>
        {
            ReportHeaderBuilder.CourseTable(input.Course, input.ReportDate),
            ExamTable(input),
            ScoreRangeTable(analysis),
            LetterTable(analysis),
            OutcomeTable(analysis),
            EvaluationTable(input.EvaluationNote)
        };
        if (input.Questions.Count > 0)
        {
            if (analysis.LearningOutcomes.Count > 0) tables.Add(MatrixTable(input));
            tables.Add(QuestionTable(input));
            tables.Add(new ReportTable(null, [new ReportColumn("Açıklama", 1, TextSpan)], [[ReportCells.Text(DifficultyLegend)]], HasHeader: false));
        }
        return new ReportSection("Analiz", true, tables);
    }

    private static ReportTable ExamTable(ExamReportInput input)
    {
        var summary = input.Analysis.Summary;
        var general = input.Analysis.General;
        var rows = new List<(string Label, ReportCell Value)>
        {
            ("Sınav Türü", ReportCells.Text(general.ExamType)),
            ("Sınav Tarihi", ReportCells.Text(ReportCells.Date(input.ExamDate))),
            ("Sınav Formatı", ReportCells.Text(general.ExamFormat))
        };
        if (input.BookletCount > 0) rows.Add(("Grup Sayısı", ReportCells.Number(input.BookletCount)));
        rows.AddRange(
        [
            ("Soru Sayısı", ReportCells.Number(general.QuestionCount)),
            ("Maksimum Puan", ReportCells.Number(general.MaximumScore)),
            ("Öğrenci Sayısı", ReportCells.Number(summary.TotalStudents)),
            ("Notlandırılan Öğrenci", ReportCells.Number(summary.ParticipatingStudents)),
            ("Girmeyen Öğrenci", ReportCells.Number(summary.AbsentStudents)),
            ("Standart Sapma", ReportCells.Number(summary.StandardDeviation)),
            ("Ortalama (0–15 dahil)", ReportCells.Number(summary.Average)),
            ("Ortalama (0–15 hariç)", ReportCells.Number(summary.AverageExcludingLowScores)),
            ("Medyan", ReportCells.Number(summary.Median)),
            ("En Düşük", ReportCells.Number(summary.Minimum)),
            ("En Yüksek", ReportCells.Number(summary.Maximum)),
            ("Geçme Sınırı", ReportCells.Number(summary.SuccessThreshold)),
            ("Geçen Öğrenci", ReportCells.Number(summary.PassedCount)),
            ("Geçme Oranı", ReportCells.Percent(summary.SuccessRate))
        ]);
        return ReportHeaderBuilder.Fields("Sınav Bilgileri", rows);
    }

    private static ReportTable ScoreRangeTable(AnalysisResponse analysis)
    {
        var rows = (analysis.ScoreRanges ?? [])
            .Reverse()
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.Label), ReportCells.Number(item.Count), ReportCells.Percent(item.Percentage)])
            .ToList();
        return new ReportTable("Puan Aralıkları", [new ReportColumn("Aralık"), new ReportColumn("Öğrenci Sayısı"), new ReportColumn("Yüzde")], rows);
    }

    private static ReportTable LetterTable(AnalysisResponse analysis)
    {
        var rows = (analysis.LetterDistribution ?? [])
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.Letter), ReportCells.Number(item.Count), ReportCells.Percent(item.Percentage)])
            .ToList();
        return new ReportTable("Harf Notu Dağılımı", [new ReportColumn("Harf"), new ReportColumn("Öğrenci Sayısı"), new ReportColumn("Yüzde")], rows);
    }

    private static ReportTable OutcomeTable(AnalysisResponse analysis)
    {
        var rows = analysis.LearningOutcomes
            .Select((item, index) => (IReadOnlyList<ReportCell>)[ReportCells.Number(index + 1), ReportCells.Text(item.Description)])
            .ToList();
        return new ReportTable("Öğrenim Çıktıları", [new ReportColumn("No"), new ReportColumn("Öğrenim Çıktısı", 12, TextSpan)], rows);
    }

    private static ReportTable EvaluationTable(string? note)
    {
        return new ReportTable("Sınavın Değerlendirmesi", [new ReportColumn("Değerlendirme", 1, TextSpan)], [[ReportCells.Text(note)]], HasHeader: false);
    }

    private static ReportTable MatrixTable(ExamReportInput input)
    {
        var rows = input.Analysis.LearningOutcomes
            .Select((outcome, index) =>
            {
                var linked = outcome.Shares.Select(item => item.QuestionNumber).ToHashSet();
                var cells = new List<ReportCell> { ReportCells.Text($"Ders Öğrenim Çıktısı - {index + 1}") };
                cells.AddRange(input.Questions.Select(question => linked.Contains(question.Number) ? new ReportCell("x") : ReportCells.Blank()));
                return (IReadOnlyList<ReportCell>)cells;
            })
            .ToList();
        return new ReportTable("Soruların Ders Öğrenim Çıktıları ile İlişkilendirilmesi", QuestionColumns(input, "Soru No"), rows);
    }

    private static ReportTable QuestionTable(ExamReportInput input)
    {
        var measured = input.Analysis.Questions.ToDictionary(item => item.QuestionNumber);
        IReadOnlyList<ReportCell> Row(string label, Func<ReportExamQuestion, ReportCell> value)
        {
            return new[] { ReportCells.Text(label) }.Concat(input.Questions.Select(value)).ToList();
        }
        return new ReportTable(
            "Soru Bilgileri",
            QuestionColumns(input, "Sorunun"),
            [
                Row("Puanı", question => ReportCells.Number(question.Points)),
                Row("Sınıf Ort.", question => ReportCells.Number(measured.GetValueOrDefault(question.Number)?.MeanPoints)),
                Row("Zor. Der.", question => ReportCells.Number(measured.GetValueOrDefault(question.Number)?.DifficultyLevel))
            ]);
    }

    private static List<ReportColumn> QuestionColumns(ExamReportInput input, string label)
    {
        var columns = new List<ReportColumn> { new(label, MatrixLabelWidth) };
        columns.AddRange(input.Questions.Select(question => new ReportColumn(ReportCells.Format(question.Number))));
        return columns;
    }
}
