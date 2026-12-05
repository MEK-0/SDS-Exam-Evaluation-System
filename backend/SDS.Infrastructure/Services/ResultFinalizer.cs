// Sınav sonuçlarını sabitler ve kesinleşmiş sonucun gerekçeli düzeltmeyle güncel tutulmasını sağlar.
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal static class ResultFinalizer
{
    public static void Finalize(ExamResult result, GradingPolicySnapshot policy, Guid? answerKeyVersionId, DateTime finalizedAt)
    {
        var score = result.Status == GradeStatus.Graded ? result.AdjustedScore ?? result.RawScore : null;
        result.FinalizedScore = score;
        result.FinalizedLetterGrade = GradeLetterCalculator.Calculate(score, policy.Thresholds);
        result.GradingPolicyVersionId = policy.VersionId;
        result.AnswerKeyVersionId = answerKeyVersionId;
        result.FinalizedAt = finalizedAt;
        result.MethodVersion = CalculationMethod.Current;
    }

    public static async Task SyncAsync(ExamResult result, IGradingPolicyReader policies, CancellationToken cancellationToken)
    {
        if (!result.FinalizedAt.HasValue) return;
        CalculationMethod.EnsureSupported(result.MethodVersion);
        var thresholds = GradeThresholds.SeedDefault;
        if (result.GradingPolicyVersionId.HasValue)
        {
            var snapshot = await policies.GetByIdAsync(result.GradingPolicyVersionId.Value, cancellationToken);
            if (snapshot is not null) thresholds = snapshot.Thresholds;
        }
        var score = result.Status == GradeStatus.Graded ? result.AdjustedScore ?? result.RawScore : null;
        result.FinalizedScore = score;
        result.FinalizedLetterGrade = GradeLetterCalculator.Calculate(score, thresholds);
    }
}
