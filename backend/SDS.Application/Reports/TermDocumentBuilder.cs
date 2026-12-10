// Dönem değerlendirme yanıtını rapor modeline dönüştürür.
using SDS.Application.Imports;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;

namespace SDS.Application.Reports;

public sealed record TermDocumentInput(ReportCourseInfo Course, DateOnly ReportDate, TermAnalysisResponse Term, CommentaryReport? Commentary = null);

public static class TermDocumentBuilder
{
    private const int FixedColumnCount = 2;

    public static ReportModel Build(TermDocumentInput input)
    {
        var term = input.Term;
        var tables = new List<ReportTable>
        {
            ReportHeaderBuilder.CourseTable(input.Course, input.ReportDate),
            StudentTable(term),
            SummaryTable(term),
            ComponentTable(term),
            LetterTable(term)
        };
        if (term.OutcomeNotice is not null)
        {
            tables.Add(new ReportTable(null, [new ReportColumn("Uyarı", 1, 8)], [[ReportCells.Text(term.OutcomeNotice.Message)]], HasHeader: false));
        }
        if (term.FreezeNotice is not null)
        {
            tables.Add(new ReportTable(null, [new ReportColumn("Sabitleme Durumu", 1, 8)], [[ReportCells.Text(term.FreezeNotice)]], HasHeader: false));
        }
        var sections = new List<ReportSection> { new("Dönem Değerlendirme", true, tables) };
        var commentary = TermCommentarySection.Build(input.Commentary);
        if (commentary is not null) sections.Add(commentary);
        return new ReportModel(ReportHeaderBuilder.Build(ReportFormTemplate.TermReport, input.Course), sections);
    }

    private static ReportTable StudentTable(TermAnalysisResponse term)
    {
        var columns = new List<(ReportColumn Column, Func<TermStudentResponse, ReportCell> Value)>
        {
            (new ReportColumn("Öğrenci No", 2.2), item => ReportCells.Text(item.StudentNumber)),
            (new ReportColumn("Ad Soyad", 4), item => ReportCells.Text(item.StudentName))
        };
        foreach (var component in term.Components ?? [])
        {
            var title = ComponentTitle(component);
            if (component.Component == ExamType.Final)
            {
                columns.Add((new ReportColumn(title, 1.5), item => ReportCells.Number(item.FinalScore)));
                columns.Add((new ReportColumn("Büt.", 1.2), item => ReportCells.Number(item.MakeUpScore)));
                columns.Add((new ReportColumn("Geçerli Sınav", 1.4), item => ReportCells.Number(item.EffectiveExamScore)));
                continue;
            }
            var type = component.Component;
            columns.Add((new ReportColumn(title, 1.5), item => ReportCells.Number(ScoreOf(item, type))));
        }
        if (term.Groups is not null)
        {
            columns.Add((new ReportColumn($"Vize Grubu (%{term.Groups.MidtermGroupWeight})", 1.6), item => ReportCells.Number(item.MidtermGroupScore)));
            columns.Add((new ReportColumn($"Final Grubu (%{term.Groups.FinalGroupWeight})", 1.6), item => ReportCells.Number(item.FinalGroupScore)));
        }
        columns.Add((new ReportColumn("Ağ. Ort.", 1.3), item => ReportCells.Number(item.WeightedScore)));
        columns.Add((new ReportColumn("Harf"), item => ReportCells.Text(item.LetterGrade)));
        var rows = term.Students
            .Select(student => (IReadOnlyList<ReportCell>)columns.Select(column => column.Value(student)).ToList())
            .ToList();
        return new ReportTable(null, columns.Select(item => item.Column).ToList(), rows, RepeatedColumns: FixedColumnCount);
    }

    private static ReportTable SummaryTable(TermAnalysisResponse term)
    {
        var summary = term.Summary;
        return ReportHeaderBuilder.Fields(
            SummaryTitle(summary.PassThreshold),
            [
                ("Toplam Öğrenci", ReportCells.Number(summary.TotalStudents)),
                ("Değerlendirilen", ReportCells.Number(summary.ParticipatingStudents)),
                ("Hiçbir Sınava Girmeyen", ReportCells.Number(summary.NeverAttendedStudents)),
                ("Ağırlıklı Ortalama", ReportCells.Number(summary.WeightedAverage)),
                ("Medyan", ReportCells.Number(summary.Median)),
                ("Standart Sapma", ReportCells.Number(summary.StandardDeviation)),
                ("En Düşük", ReportCells.Number(summary.Minimum)),
                ("En Yüksek", ReportCells.Number(summary.Maximum)),
                ("Geçen Öğrenci", ReportCells.Number(summary.PassedCount)),
                ("Geçme Oranı", ReportCells.Percent(summary.SuccessRate))
            ]);
    }

    private static string SummaryTitle(decimal? passThreshold)
    {
        return passThreshold.HasValue
            ? $"Dönem Özeti (geçme: DC ve üstü, en az {ReportCells.Format(passThreshold.Value)})"
            : "Dönem Özeti";
    }

    private static ReportTable ComponentTable(TermAnalysisResponse term)
    {
        var rows = (term.Components ?? [])
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Text(ExamTypeCodes.GetDisplayName(item.Component)),
                ReportCells.Percent(item.Weight),
                ReportCells.Number(item.Average)
            ])
            .ToList();
        return new ReportTable("Bileşen Ortalamaları", [new ReportColumn("Bileşen", 2), new ReportColumn("Ağırlık"), new ReportColumn("Ortalama")], rows);
    }

    private static ReportTable LetterTable(TermAnalysisResponse term)
    {
        var rows = term.LetterDistribution
            .Select(item => (IReadOnlyList<ReportCell>)[ReportCells.Text(item.Letter), ReportCells.Number(item.Count)])
            .ToList();
        return new ReportTable("Harf Notu Dağılımı", [new ReportColumn("Harf"), new ReportColumn("Öğrenci Sayısı")], rows);
    }

    private static string ComponentTitle(TermComponentResponse component)
    {
        return $"{ExamTypeCodes.GetDisplayName(component.Component)} (%{ReportCells.Format(component.Weight)})";
    }

    private static decimal? ScoreOf(TermStudentResponse student, ExamType component)
    {
        return component switch
        {
            ExamType.Midterm => student.MidtermScore,
            ExamType.Final => student.EffectiveExamScore,
            ExamType.MakeUp => student.MakeUpScore,
            ExamType.Project => student.ProjectScore,
            ExamType.Homework => student.HomeworkScore,
            ExamType.Practice => student.PracticeScore,
            ExamType.Quiz => student.QuizScore,
            _ => null
        };
    }
}
