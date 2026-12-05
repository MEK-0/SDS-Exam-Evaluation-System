// Sınav raporunun soru analizi ve öğrenme çıktısı sayfalarını kurar.
using SDS.Application.Analysis;

namespace SDS.Application.Reports;

internal static class ExamDetailSections
{
    public static ReportSection Questions(AnalysisResponse analysis)
    {
        var columns = new List<ReportColumn>
        {
            new("Soru"),
            new("Başarı Oranı", 1.6),
            new("Doğru"),
            new("Katılan"),
            new("Azami Puan", 1.4),
            new("Ortalama Puan", 1.6),
            new("Yanlış"),
            new("Boş"),
            new("Güçlük"),
            new("Zorluk Derecesi", 1.4),
            new("Ayırt Edicilik", 1.8)
        };
        var rows = analysis.Questions
            .Select(item => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Number(item.QuestionNumber),
                ReportCells.Percent(item.SuccessRate),
                ReportCells.Number(item.CorrectCount),
                ReportCells.Number(item.ParticipatingCount),
                ReportCells.Number(item.MaximumPoints),
                ReportCells.Number(item.AverageScore),
                ReportCells.Number(item.WrongCount),
                ReportCells.Number(item.BlankCount),
                ReportCells.Number(item.Difficulty),
                ReportCells.Number(item.DifficultyLevel),
                item.Discrimination.HasValue ? ReportCells.Number(item.Discrimination) : ReportCells.Text(item.DiscriminationNote)
            ])
            .ToList();
        return new ReportSection("Soru Analizi", false, [new ReportTable(null, columns, rows)]);
    }

    public static ReportSection LearningOutcomes(AnalysisResponse analysis)
    {
        var columns = new List<ReportColumn>
        {
            new("#"),
            new("Öğrenme Çıktısı", 8),
            new("Eşleşen Sorular", 4),
            new("Başarı Oranı", 1.6),
            new("Dağıtılan Puan", 1.6),
            new("Durum", 1.8),
            new("Ölçen Soru", 1.3),
            new("İlişkili Öğrenci", 1.4)
        };
        var rows = analysis.LearningOutcomes
            .Select((item, index) => (IReadOnlyList<ReportCell>)
            [
                ReportCells.Number(index + 1),
                ReportCells.Text(item.Description),
                ReportCells.Text(string.Join(", ", item.Shares.Select(Share))),
                ReportCells.Percent(item.RoundedSuccessRate),
                ReportCells.Number(item.DistributedPoints),
                ReportCells.Text(item.Status),
                ReportCells.Number(item.MeasuringQuestionCount),
                ReportCells.Number(item.StudentCount)
            ])
            .ToList();
        return new ReportSection("Öğrenme Çıktıları", false, [new ReportTable(null, columns, rows)]);
    }

    private static string Share(OutcomeQuestionShareResponse share)
    {
        return share.SharePercent == 100m ? $"S{share.QuestionNumber}" : $"S{share.QuestionNumber} (%{ReportCells.Format(share.SharePercent)})";
    }
}
