// Öğrenme çıktısı başarısının soru bazlı katkılarını ve başarı durumunu hesaplar.
namespace SDS.Application.Analysis;

public sealed record OutcomeQuestionMeasure(int QuestionNumber, decimal Points, decimal SharePercent, bool IsExcluded, decimal? SuccessRate);

public sealed record OutcomeContributionResponse(
    int QuestionNumber,
    decimal Points,
    decimal SharePercent,
    bool IsExcluded,
    decimal? SuccessRate,
    decimal? Contribution);

public sealed record OutcomeBreakdown(
    decimal? SuccessRate,
    decimal? RoundedSuccessRate,
    decimal DistributedPoints,
    int MeasuringQuestionCount,
    IReadOnlyList<OutcomeContributionResponse> Contributions);

public static class OutcomeBreakdownCalculator
{
    public const string Successful = "Başarılı";
    public const string Low = "Düşük";
    public const string NotMeasured = "Ölçülmedi";

    public static OutcomeBreakdown Calculate(IReadOnlyCollection<OutcomeQuestionMeasure> questions)
    {
        var achievement = OutcomeAchievementCalculator.Calculate(questions
            .Select(item => new OutcomeQuestionInput(item.Points, item.SharePercent, item.IsExcluded, item.SuccessRate))
            .ToList());
        return new OutcomeBreakdown(
            achievement.SuccessRate,
            AnalysisRounding.Round(achievement.SuccessRate),
            AnalysisRounding.Round(achievement.DistributedPoints),
            questions.Count(item => !item.IsExcluded),
            Contributions(questions));
    }

    public static string Status(int linkCount, decimal? successRate, decimal threshold)
    {
        if (linkCount == 0) return NotMeasured;
        if (!successRate.HasValue) return ItemAnalysisCalculator.InsufficientData;
        return successRate.Value >= threshold ? Successful : Low;
    }

    private static List<OutcomeContributionResponse> Contributions(IReadOnlyCollection<OutcomeQuestionMeasure> questions)
    {
        var totalWeight = questions.Where(IsMeasured).Sum(Weight);
        var weightedTotal = 0m;
        var previous = 0m;
        var contributions = new List<OutcomeContributionResponse>();
        foreach (var question in questions)
        {
            decimal? contribution = null;
            if (IsMeasured(question) && totalWeight != 0)
            {
                weightedTotal += question.SuccessRate!.Value * Weight(question);
                var cumulative = AnalysisRounding.Round(weightedTotal / totalWeight);
                contribution = cumulative - previous;
                previous = cumulative;
            }
            contributions.Add(new OutcomeContributionResponse(
                question.QuestionNumber,
                question.Points,
                question.SharePercent,
                question.IsExcluded,
                question.IsExcluded ? null : AnalysisRounding.Round(question.SuccessRate),
                contribution));
        }
        return contributions;
    }

    private static bool IsMeasured(OutcomeQuestionMeasure question)
    {
        return !question.IsExcluded && question.SuccessRate.HasValue;
    }

    private static decimal Weight(OutcomeQuestionMeasure question)
    {
        return question.Points * question.SharePercent;
    }
}
