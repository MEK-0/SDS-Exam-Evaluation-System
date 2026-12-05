// Dönem özet istatistiklerini ve geçme oranının açık ve sabitlenmiş dönemde aynı kaldığını doğrular.
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.Admin;
using SDS.Application.Analysis;
using SDS.Application.Organization;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class TermSummaryTests
{
    [Fact]
    public async Task Y5_21_TermSummaryStatistics()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, dc: 55), default);
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Final, ("111111111", 90m), ("222222222", 52m), ("333333333", 55m));

        var live = (await fixture.TermReport.GetAsync(fixture.CourseId, default))!;
        await fixture.Organization.ChangeTermStatusAsync(fixture.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        var frozen = (await fixture.TermReport.GetAsync(fixture.CourseId, default))!;

        Assert.True(frozen.IsFrozen);
        foreach (var summary in new[] { live.Summary, frozen.Summary })
        {
            Assert.Equal(2, summary.PassedCount);
            Assert.Equal(66.67m, AnalysisRounding.Round(summary.SuccessRate!.Value));
            Assert.Equal(65.67m, AnalysisRounding.Round(summary.WeightedAverage!.Value));
            Assert.Equal(55m, summary.Median);
            Assert.Equal(17.25m, summary.StandardDeviation);
            Assert.Equal(52m, summary.Minimum);
            Assert.Equal(90m, summary.Maximum);
        }
        Assert.Equal(3, frozen.LetterDistribution.Sum(item => item.Count));
    }

    private static UpdateGradingPolicyRequest Policy(decimal aa, decimal dc)
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = aa,
            BaMinimum = 85,
            BbMinimum = 80,
            CbMinimum = 70,
            CcMinimum = 60,
            DcMinimum = dc,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = "Test gerekçesi"
        };
    }
}
