// Öğrenme çıktısı başarısını soru puanı ve puan payı ağırlıklı olarak hesaplar.
namespace SDS.Application.Analysis;

public sealed record OutcomeQuestionInput(decimal Points, decimal SharePercent, bool IsExcluded, decimal? SuccessRate);
public sealed record OutcomeAchievement(decimal? SuccessRate, decimal DistributedPoints);

public static class OutcomeAchievementCalculator
{
    public static OutcomeAchievement Calculate(IReadOnlyCollection<OutcomeQuestionInput> questions)
    {
        var included = questions.Where(item => !item.IsExcluded).ToList();
        var distributed = included.Sum(item => item.Points * item.SharePercent / 100m);
        var measured = included.Where(item => item.SuccessRate.HasValue).ToList();
        var weight = measured.Sum(item => item.Points * item.SharePercent);
        decimal? successRate = weight == 0 ? null : measured.Sum(item => item.SuccessRate!.Value * item.Points * item.SharePercent) / weight;
        return new OutcomeAchievement(successRate, distributed);
    }
}
