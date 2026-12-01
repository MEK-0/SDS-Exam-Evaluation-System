// KK7: arşivlenmiş dönemin not kuralı sürümünün sonradan değiştirilemediğini ve dönem raporunun eski kuralı kullandığını sınar.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ArchivedTermPolicyTests
{
    [Fact]
    public async Task KK7_Y6_12_ArchivedTermIgnoresNewPolicy()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Request(aa: 95, ba: 85), default);
        await setup.AddCompletedExamAsync(ExamType.Midterm, 90m);
        await setup.AddCompletedExamAsync(ExamType.Final, 90m);
        Assert.Equal("BA", (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students.Single().LetterGrade);

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Archived }, default);

        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Admin.UpdateGradingPolicyAsync(Request(aa: 80, ba: 70), default));
        Assert.Equal("BA", (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students.Single().LetterGrade);
    }

    private static UpdateGradingPolicyRequest Request(decimal aa, decimal ba)
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = aa,
            BaMinimum = ba,
            BbMinimum = 60,
            CbMinimum = 55,
            CcMinimum = 50,
            DcMinimum = 40,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = "Test gerekçesi"
        };
    }
}
