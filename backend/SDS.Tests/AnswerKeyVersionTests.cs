// T2-05: cevap anahtarı değişikliğinin yeni değişmez sürüm üretmesini ve sürüm geçmişinin ders erişimiyle sınırlı olmasını sınar.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class AnswerKeyVersionTests
{
    [Fact]
    public async Task Y6_9_AnswerKeyChangeCreatesNewVersion()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        var firstContent = await fixture.Context.ExamAnswerKeyVersions.AsNoTracking().Where(item => item.VersionNo == 1).Select(item => item.ContentJson).SingleAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "ABCD")));

        var versions = await fixture.AnswerKeys.GetVersionsAsync(fixture.ExamId, default);

        Assert.NotNull(versions);
        Assert.Equal([2, 1], versions.Select(item => item.VersionNo).ToArray());
        Assert.True(versions.First().IsCurrent);
        Assert.False(versions.Last().IsCurrent);
        Assert.All(versions, item => Assert.Equal("Eğitmen", item.CreatedByName));
        var stored = await fixture.Context.ExamAnswerKeyVersions.AsNoTracking().OrderBy(item => item.VersionNo).ToListAsync();
        Assert.Equal(firstContent, stored[0].ContentJson);
        Assert.NotEqual(stored[0].ContentJson, stored[1].ContentJson);
        Assert.Contains("\"BookletCode\":\"A\"", stored[0].ContentJson);
        Assert.Equal(100m, stored[1].MaximumScore);
        Assert.Equal(4, stored[1].QuestionCount);
        Assert.Equal(AnswerKeyStatus.Validated, stored[1].Status);
        Assert.Equal(1, await fixture.Context.ExamAnswerKeys.CountAsync(item => item.ExamId == fixture.ExamId));
    }

    [Fact]
    public async Task Y6_9_VersionHistoryRequiresCourseAccess()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        var outsider = new AnswerKeyService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Outsider), new AuditLog(fixture.Context, fixture.Outsider), fixture.Outsider);

        Assert.Null(await outsider.GetVersionsAsync(fixture.ExamId, default));
        Assert.Null(await fixture.AnswerKeys.GetVersionsAsync(Guid.NewGuid(), default));
        Assert.NotNull(await fixture.AnswerKeys.GetVersionsAsync(fixture.ExamId, default));
    }
}
