// T2-05: not kuralı sürümlerinin değişmezliğini, dönem bazlı okunmasını, fakülte sınırını, gerekçe/denetim kuralını ve bütünleme politikasını sınar.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class GradingPolicyVersionTests
{
    [Fact]
    public async Task Y6_11_PolicyEditCreatesNewVersionAndKeepsOld()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var first = await setup.Admin.UpdateGradingPolicyAsync(Request(aa: 95, ba: 85), default);
        var second = await setup.Admin.UpdateGradingPolicyAsync(Request(aa: 90, ba: 80), default);

        var versions = await setup.Context.GradingPolicyVersions.AsNoTracking().OrderBy(item => item.VersionNo).ToListAsync();
        Assert.Equal(2, versions.Count);
        Assert.Equal([1, 2], versions.Select(item => item.VersionNo).ToArray());
        Assert.Equal(95m, versions[0].AaMinimum);
        Assert.Equal(90m, versions[1].AaMinimum);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, second.VersionNo);
        Assert.Equal(setup.FacultyId, second.FacultyId);
        var history = await setup.Admin.GetGradingPolicyVersionsAsync(null, default);
        Assert.Equal([2, 1], history.Select(item => item.VersionNo).ToArray());
    }

    [Fact]
    public async Task Y6_11_ReaderReturnsVersionEffectiveForTerm()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var spring = await setup.AddTermAsync("2026-2027", TermSeason.Spring);
        var nextFall = await setup.AddTermAsync("2027-2028", TermSeason.Fall);
        await setup.Admin.UpdateGradingPolicyAsync(Request(aa: 95, ba: 85), default);
        var laterRequest = Request(aa: 90, ba: 80);
        laterRequest.EffectiveTermId = spring.Id;
        await setup.Admin.UpdateGradingPolicyAsync(laterRequest, default);

        Assert.Equal(1, (await setup.Reader.GetForTermAsync(setup.FacultyId, setup.TermId, default)).VersionNo);
        Assert.Equal(2, (await setup.Reader.GetForTermAsync(setup.FacultyId, spring.Id, default)).VersionNo);
        Assert.Equal(2, (await setup.Reader.GetForTermAsync(setup.FacultyId, nextFall.Id, default)).VersionNo);
        var otherFaculty = await setup.Reader.GetForTermAsync(Guid.NewGuid(), setup.TermId, default);
        Assert.Null(otherFaculty.VersionId);
        Assert.Equal(88m, otherFaculty.Thresholds.Aa);
        Assert.Equal(1, (await setup.Reader.GetForCourseAsync(setup.CourseId, default)).VersionNo);
    }

    [Fact]
    public async Task Y6_11_FacultyDeanCannotVersionOtherFacultyPolicy()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var foreignDean = new AdminService(fixture.Context, fixture.User(AccessRole.ForeignDean), fixture.Policy(AccessRole.ForeignDean), new AuditLog(fixture.Context, fixture.User(AccessRole.ForeignDean)));
        var ownDean = new AdminService(fixture.Context, fixture.User(AccessRole.DeanWithoutStaff), fixture.Policy(AccessRole.DeanWithoutStaff), new AuditLog(fixture.Context, fixture.User(AccessRole.DeanWithoutStaff)));
        var request = Request(aa: 95, ba: 85);
        request.FacultyId = fixture.OwnFacultyId;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => foreignDean.UpdateGradingPolicyAsync(request, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => foreignDean.GetGradingPolicyVersionsAsync(fixture.OwnFacultyId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => foreignDean.GetGradingPolicyAsync(fixture.OwnFacultyId, null, default));
        Assert.Empty(fixture.Context.GradingPolicyVersions);

        var created = await ownDean.UpdateGradingPolicyAsync(request, default);
        Assert.Equal(fixture.OwnFacultyId, created.FacultyId);
        Assert.Empty(await foreignDean.GetGradingPolicyVersionsAsync(null, default));
    }

    [Fact]
    public async Task Y6_11_NonDeanCannotReadOrWritePolicyVersions()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.OwnDepartmentHead, AccessRole.NoRole })
        {
            var service = new AdminService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetGradingPolicyVersionsAsync(null, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateGradingPolicyAsync(Request(aa: 95, ba: 85), default));
        }
    }

    [Fact]
    public async Task Y6_11_NewVersionRejectedForClosedOrArchivedTerm()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var spring = await setup.AddTermAsync("2026-2027", TermSeason.Spring);

        await setup.SetTermStatusAsync(spring.Id, TermStatus.Closed);
        var closedRequest = Request(aa: 95, ba: 85);
        closedRequest.EffectiveTermId = spring.Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Admin.UpdateGradingPolicyAsync(closedRequest, default));

        var affectedRequest = Request(aa: 95, ba: 85);
        affectedRequest.EffectiveTermId = setup.TermId;
        var affected = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Admin.UpdateGradingPolicyAsync(affectedRequest, default));
        Assert.Contains("kapalı veya arşivlenmiş", affected.Message);

        await setup.SetTermStatusAsync(spring.Id, TermStatus.Archived);
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Admin.UpdateGradingPolicyAsync(closedRequest, default));
        Assert.Empty(setup.Context.GradingPolicyVersions);
    }

    [Fact]
    public async Task Y6_11_PolicyVersionRequiresReasonAndWritesAudit()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var missing = Request(aa: 95, ba: 85);
        missing.Reason = "   ";
        await Assert.ThrowsAsync<ArgumentException>(() => setup.Admin.UpdateGradingPolicyAsync(missing, default));
        Assert.Empty(setup.Context.GradingPolicyVersions);

        var request = Request(aa: 95, ba: 85);
        request.Reason = "  Fakülte kurulu kararı  ";
        var created = await setup.Admin.UpdateGradingPolicyAsync(request, default);

        var entry = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradingPolicyChanged);
        Assert.Equal("Fakülte kurulu kararı", entry.Reason);
        Assert.Equal("GradingPolicyVersion", entry.TargetType);
        Assert.Equal(created.Id, entry.TargetId);
        Assert.Equal(setup.FacultyId, entry.FacultyId);
        Assert.Contains("Sürüm=1", entry.NewValue);
    }

    [Fact]
    public void Y6_11_NoDirectReadsOfGradingPolicyTable()
    {
        var backend = FindBackendDirectory();
        var allowed = new[] { "SdsDbContext.cs", "GradingPolicyReader.cs" };
        var offenders = new[] { "SDS.Application", "SDS.Infrastructure", "SDS.Api" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(backend, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .Where(path => !allowed.Contains(Path.GetFileName(path)))
            .Where(path => Regex.IsMatch(File.ReadAllText(path).Replace("GradingPolicyVersions.Add(", string.Empty), @"(?<![A-Za-z])GradingPolicyVersions(?![A-Za-z])|\.GradingPolicies\."))
            .Select(path => Path.GetRelativePath(backend, path))
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public async Task R18_3_MakeUpPolicyOnlyIfHigherKeepsFinal()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var request = Request(aa: 88, ba: 80);
        request.MakeUpPolicy = MakeUpPolicy.OnlyIfHigher;
        await setup.Admin.UpdateGradingPolicyAsync(request, default);
        await setup.AddCompletedExamAsync(ExamType.Midterm, 70m);
        await setup.AddCompletedExamAsync(ExamType.Final, 80m);
        await setup.AddCompletedExamAsync(ExamType.MakeUp, 60m);

        var student = (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students.Single();
        Assert.Equal(80m, student.EffectiveExamScore);
        Assert.Equal(76m, student.WeightedScore);

        Assert.Equal((80m, "Final", 76m), TermAnalysisCalculator.Calculate(70, 80, 60, 40, 60, MakeUpPolicy.OnlyIfHigher));
        Assert.Equal((90m, "Bütünleme", 82m), TermAnalysisCalculator.Calculate(70, 40, 90, 40, 60, MakeUpPolicy.OnlyIfHigher));
        Assert.Equal((90m, "Bütünleme", 82m), TermAnalysisCalculator.Calculate(70, null, 90, 40, 60, MakeUpPolicy.OnlyIfHigher));
    }

    [Fact]
    public async Task R18_3_DefaultPolicyUnchanged()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.AddCompletedExamAsync(ExamType.Midterm, 70m);
        await setup.AddCompletedExamAsync(ExamType.Final, 80m);
        await setup.AddCompletedExamAsync(ExamType.MakeUp, 60m);

        var student = (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students.Single();
        Assert.Equal(60m, student.EffectiveExamScore);
        Assert.Equal(64m, student.WeightedScore);
        Assert.Equal("CC", student.LetterGrade);
        Assert.Equal(MakeUpPolicy.ReplacesFinal, new UpdateGradingPolicyRequest().MakeUpPolicy);
        Assert.Equal((60m, "Bütünleme", 64m), TermAnalysisCalculator.Calculate(70, 80, 60));
        var stored = await setup.Admin.UpdateGradingPolicyAsync(Request(aa: 88, ba: 80), default);
        Assert.Equal(MakeUpPolicy.ReplacesFinal, stored.MakeUpPolicy);
    }

    private static UpdateGradingPolicyRequest Request(decimal aa, decimal ba)
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = aa,
            BaMinimum = ba,
            BbMinimum = 73,
            CbMinimum = 66,
            CcMinimum = 60,
            DcMinimum = 50,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = "Test gerekçesi"
        };
    }

    private static string FindBackendDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "SDS.Infrastructure"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("backend dizini bulunamadı.");
    }
}
