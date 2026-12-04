// Açık uçlu sonucun ölçekli puanını ve mevcut bonusla birlikte nihai notunu belirler.
using SDS.Application.OpenEnded;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal static class OpenEndedResultScoring
{
    public static decimal AdjustedFor(ExamResult result, decimal rawScore, decimal maximumScore)
    {
        var bonus = result.Adjustments.Where(item => item.Type == GradeAdjustmentType.Bonus).Sum(item => item.Amount);
        return OpenEndedScoreCalculator.ApplyBonus(OpenEndedScoreCalculator.Scale(rawScore, maximumScore), bonus);
    }

    public static bool HasSameRawScore(ExamResult result, decimal rawScore, decimal maximumScore)
    {
        return result.Status == GradeStatus.Graded
            && result.RawScore == rawScore
            && result.ScaledScore == OpenEndedScoreCalculator.Scale(rawScore, maximumScore);
    }

    public static void ApplyDraftEntry(ExamResult result, decimal rawScore, decimal maximumScore)
    {
        if (HasSameRawScore(result, rawScore, maximumScore)) return;
        result.AdjustedScore = AdjustedFor(result, rawScore, maximumScore);
        result.RawScore = rawScore;
        result.ScaledScore = OpenEndedScoreCalculator.Scale(rawScore, maximumScore);
        result.Status = GradeStatus.Graded;
    }

    public static void CompleteMissingScale(ExamResult result, decimal maximumScore)
    {
        if (result.Status != GradeStatus.Graded || result.RawScore is null || result.ScaledScore is not null) return;
        if (maximumScore != 100m) result.AdjustedScore = AdjustedFor(result, result.RawScore.Value, maximumScore);
        result.ScaledScore = OpenEndedScoreCalculator.Scale(result.RawScore.Value, maximumScore);
    }
}
