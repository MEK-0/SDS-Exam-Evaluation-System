// Öğrenme çıktısı başarı eşiğinin not kuralı sürümünde saklanmasını ve korunmasını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using Xunit;

namespace SDS.Tests;

public sealed class OutcomeThresholdPolicyTests
{
    [Fact]
    public async Task Y5_15_OutcomeThresholdIsVersionedAndKeptWhenOmitted()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();

        var initial = await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, dc: 50), default);
        var changed = await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, dc: 50, outcomeThreshold: 0), default);
        var kept = await fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 91, dc: 50), default);

        Assert.Equal(60m, initial.OutcomeSuccessThreshold);
        Assert.Equal(0m, changed.OutcomeSuccessThreshold);
        Assert.Equal(0m, kept.OutcomeSuccessThreshold);
        var stored = await fixture.Context.GradingPolicyVersions.AsNoTracking()
            .OrderBy(item => item.VersionNo)
            .Select(item => item.OutcomeSuccessThreshold)
            .ToListAsync();
        Assert.Equal([60m, 0m, 0m], stored);
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, dc: 50, outcomeThreshold: 101), default));
    }

    private static UpdateGradingPolicyRequest Policy(decimal aa, decimal dc, decimal? outcomeThreshold = null)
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
            OutcomeSuccessThreshold = outcomeThreshold,
            Reason = "Test gerekçesi"
        };
    }
}
