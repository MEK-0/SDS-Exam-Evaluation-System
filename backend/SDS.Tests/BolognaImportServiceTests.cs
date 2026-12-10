// Bologna fark önizlemesi, onaylı uygulama, kopyaya düşme ve yetki kurallarını doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Bologna;
using SDS.Application.Catalog;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BolognaImportServiceTests
{
    private const string Maths = "3301151";
    private const string Physics = "3301152";
    private const string Internship = "3301853";
    private const string DataStructures = "3301900";

    [Fact]
    public async Task KK3_Y2_31_DiffShowsAddedChangedRemovedOutcomes()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await ImportAsync(fixture, "v1.json", Maths, Physics, Internship);

        var preview = await PreviewAsync(fixture, "v2.json");

        var maths = preview.Courses.Single(item => item.Code == Maths);
        Assert.Equal(BolognaChangeKind.Changed, maths.Kind);
        Assert.True(maths.CoordinatorChanged);
        Assert.Contains(maths.FieldChanges, item => item.Field == "ects" && item.OldValue == "6" && item.NewValue == "7");
        Assert.Equal("D.Ö.Ç.2", Assert.Single(maths.OutcomeChanges, item => item.Kind == OutcomeChangeKind.Changed).OldCode);
        Assert.Equal("Türev kurallarını uygulayabilme", Assert.Single(maths.OutcomeChanges, item => item.Kind == OutcomeChangeKind.Added).NewDescription);
        Assert.Equal("D.Ö.Ç.3", Assert.Single(maths.OutcomeChanges, item => item.Kind == OutcomeChangeKind.Removed).OldCode);
        Assert.Equal(BolognaChangeKind.New, preview.Courses.Single(item => item.Code == DataStructures).Kind);
        Assert.Equal(BolognaChangeKind.Removed, preview.Courses.Single(item => item.Code == Physics).Kind);
        Assert.DoesNotContain(preview.Courses, item => item.Code == Internship);
        Assert.Equal(1, preview.UnchangedCount);
    }

    [Fact]
    public async Task KK3_Y2_31_ChangesAppliedOnlyAfterApproval()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await ImportAsync(fixture, "v1.json", Maths, Physics, Internship);
        var before = await StateAsync(fixture);

        var preview = await PreviewAsync(fixture, "v2.json");
        Assert.Equal(before, await StateAsync(fixture));

        var result = await Service(fixture).ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [Maths, Physics] }, default);

        Assert.Equal(new ApplyBolognaResponse(0, 1, 1, 1), result);
        var maths = await CourseAsync(fixture, Maths);
        Assert.Equal(7, maths.Ects);
        Assert.Equal("misal.isikci@sds.local", maths.CoordinatorUsername);
        Assert.Equal([1, 2], maths.OutcomeSetVersions.Select(item => item.VersionNo).OrderBy(item => item));
        Assert.Equal(3, maths.OutcomeSetVersions.Single(item => item.VersionNo == 1).Outcomes.Count);
        Assert.False((await CourseAsync(fixture, Physics)).IsActive);
        Assert.False(await fixture.Context.CatalogCourses.AnyAsync(item => item.Code == DataStructures));
        Assert.Equal(2, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.BolognaImportApplied));
    }

    [Fact]
    public async Task KK3_Y2_31_ReimportIsIdempotent()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await ImportAsync(fixture, "v1.json", Maths, Physics, Internship);
        var versions = await fixture.Context.LearningOutcomeSetVersions.CountAsync();

        var preview = await PreviewAsync(fixture, "v1.json");

        Assert.DoesNotContain(preview.Courses, item => item.Kind != BolognaChangeKind.Removed);
        Assert.Equal("ERS101", Assert.Single(preview.Courses).Code);
        Assert.Equal(3, preview.UnchangedCount);
        Assert.Equal(versions, await fixture.Context.LearningOutcomeSetVersions.CountAsync());
    }

    [Fact]
    public async Task Y2_31_ApplyAfterCatalogChangeIsRejected()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = Service(fixture);
        var first = await PreviewAsync(fixture, "v1.json");
        var stale = await PreviewAsync(fixture, "v1.json");
        await service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = first.PreviewId, CourseCodes = [Maths] }, default);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = stale.PreviewId, CourseCodes = [Physics] }, default));

        Assert.False(await fixture.Context.CatalogCourses.AnyAsync(item => item.Code == Physics));
    }

    [Fact]
    public async Task Y2_31_InvalidSelectionAppliesNothing()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var preview = await PreviewAsync(fixture, "v1.json");
        var service = Service(fixture);

        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [Maths, "YOK"] }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId }, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = Guid.NewGuid(), CourseCodes = [Maths] }, default));

        Assert.False(await fixture.Context.CatalogCourses.AnyAsync(item => item.Code == Maths));
    }

    [Fact]
    public async Task Y2_31_EmptyOutcomesDoNotDeleteExisting()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await ImportAsync(fixture, "v1.json", Maths);
        var json = BolognaFixtures.Read("v1.json").Replace("\"ects\": 6", "\"ects\": 5");
        var emptied = System.Text.RegularExpressions.Regex.Replace(json, "\"learningOutcomes\": \\[[^\\]]*\\]", "\"learningOutcomes\": []");
        var service = Service(fixture);

        var preview = await service.PreviewFromFileAsync(fixture.OwnDepartmentId, new MemoryStream(Encoding.UTF8.GetBytes(emptied)), "bos.json", default);
        var maths = preview.Courses.Single(item => item.Code == Maths);
        var result = await service.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [Maths] }, default);

        Assert.Empty(maths.OutcomeChanges);
        Assert.Single(maths.Warnings);
        Assert.Equal(0, result.NewOutcomeVersions);
        Assert.Equal(3, Assert.Single((await CourseAsync(fixture, Maths)).OutcomeSetVersions).Outcomes.Count);
    }

    [Fact]
    public async Task Y1_2_BrokenFileWritesNothing()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = Service(fixture);
        var courses = await fixture.Context.CatalogCourses.CountAsync();

        await Assert.ThrowsAsync<ImportValidationException>(() => service.PreviewFromFileAsync(fixture.OwnDepartmentId, new MemoryStream(Encoding.UTF8.GetBytes("{")), "bozuk.json", default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewFromFileAsync(fixture.OwnDepartmentId, new MemoryStream(), "ders.csv", default));

        Assert.Equal(courses, await fixture.Context.CatalogCourses.CountAsync());
        Assert.Equal(0, await fixture.Context.BolognaPreviews.CountAsync());
    }

    [Fact]
    public async Task Y2_10_LiveFailureFallsBackToSnapshot()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var live = new FakeLiveBolognaSource { Catalog = await BolognaFixtures.CatalogAsync("v1.json") };
        var service = Service(fixture, live: live);

        var fresh = await service.PreviewFromBolognaAsync(fixture.OwnDepartmentId, default);
        live.Catalog = null;
        var fallback = await service.PreviewFromBolognaAsync(fixture.OwnDepartmentId, default);

        Assert.Equal(LearningOutcomeSource.Live, fresh.Source);
        Assert.Null(fresh.FallbackReason);
        Assert.Equal(LearningOutcomeSource.Snapshot, fallback.Source);
        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), fallback.RetrievedAt);
        Assert.Equal("Bologna sitesine ulaşılamadı.", fallback.FallbackReason);
        Assert.Equal(fresh.TotalCourses, fallback.TotalCourses);
        Assert.Equal(2, live.Calls);
    }

    [Fact]
    public async Task Y2_10_FirstSnapshotComesFromConfiguredFile()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = Service(fixture, snapshotPath: BolognaFixtures.PathOf("v2.json"));

        var preview = await service.PreviewFromBolognaAsync(fixture.OwnDepartmentId, default);

        Assert.Equal(LearningOutcomeSource.Snapshot, preview.Source);
        Assert.Equal(3, preview.TotalCourses);
        Assert.Equal(1, await fixture.Context.BolognaSnapshots.CountAsync());
    }

    [Fact]
    public async Task Y2_10_LiveFailureWithoutAnyCopyIsReported()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var exception = await Assert.ThrowsAsync<BolognaUnavailableException>(() => Service(fixture, snapshotPath: "yok.json").PreviewFromBolognaAsync(fixture.OwnDepartmentId, default));

        Assert.Contains("Kayıtlı bir kopya da bulunmuyor.", exception.Message);
        Assert.Equal(0, await fixture.Context.BolognaPreviews.CountAsync());
    }

    [Fact]
    public async Task Y2_10_OtherDepartmentHasNoLiveProgram()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var live = new FakeLiveBolognaSource { Catalog = await BolognaFixtures.CatalogAsync("v1.json") };

        await Assert.ThrowsAsync<ArgumentException>(() => Service(fixture, AccessRole.OtherDepartmentHead, live).PreviewFromBolognaAsync(fixture.OtherDepartmentId, default));

        Assert.Equal(0, live.Calls);
    }

    [Theory]
    [InlineData(AccessRole.OwnDepartmentHead, true)]
    [InlineData(AccessRole.DeanWithoutStaff, false)]
    [InlineData(AccessRole.SystemAdmin, false)]
    [InlineData(AccessRole.Responsible, false)]
    [InlineData(AccessRole.Assistant, false)]
    [InlineData(AccessRole.OtherDepartmentHead, false)]
    [InlineData(AccessRole.ForeignDean, false)]
    [InlineData(AccessRole.NoRole, false)]
    public async Task Y2_10_OnlyDepartmentHeadCanApply(AccessRole role, bool allowed)
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var preview = await PreviewAsync(fixture, "v1.json");
        var request = new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [Maths] };

        if (allowed)
        {
            Assert.Equal(1, (await Service(fixture, role).ApplyAsync(fixture.OwnDepartmentId, request, default)).NewCourses);
            return;
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(fixture, role).ApplyAsync(fixture.OwnDepartmentId, request, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(fixture, role).PreviewFromBolognaAsync(fixture.OwnDepartmentId, default));
        Assert.False(await fixture.Context.CatalogCourses.AnyAsync(item => item.Code == Maths));
    }

    [Fact]
    public async Task R15_2_CourseShowsCurrentCatalogVersionAndBindsItWithoutNetwork()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await ImportAsync(fixture, "v1.json", Maths);
        var catalog = await CourseAsync(fixture, Maths);
        var course = await fixture.Context.Courses.SingleAsync(item => item.Id == fixture.CourseId);
        course.CatalogCourseId = catalog.Id;
        await fixture.Context.SaveChangesAsync();
        var service = new CatalogService(fixture.Context, fixture.Policy(AccessRole.Responsible), new AuditLog(fixture.Context, fixture.User(AccessRole.Responsible)));

        var state = await service.GetOutcomeSetAsync(fixture.CourseId, default);
        var changed = await service.ChangeOutcomeSetAsync(fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = state!.CurrentVersion!.Id, Confirm = true }, default);

        Assert.Null(state.BoundVersion);
        Assert.True(state.CanChange);
        Assert.Equal(3, state.CurrentVersion.Outcomes.Count);
        Assert.Equal(state.CurrentVersion.Id, changed!.OutcomeSet.BoundVersion!.Id);
    }

    private static BolognaImportService Service(AccessFixture fixture, AccessRole role = AccessRole.OwnDepartmentHead, ILiveBolognaSource? live = null, string? snapshotPath = null)
    {
        return new BolognaImportService(
            fixture.Context,
            fixture.User(role),
            fixture.Policy(role),
            new AuditLog(fixture.Context, fixture.User(role)),
            live ?? new FakeLiveBolognaSource(),
            new BolognaOptions { DepartmentName = InstitutionDefaults.DepartmentName, SnapshotPath = snapshotPath });
    }

    private static async Task<BolognaPreviewResponse> PreviewAsync(AccessFixture fixture, string name)
    {
        await using var stream = BolognaFixtures.Open(name);
        return await Service(fixture).PreviewFromFileAsync(fixture.OwnDepartmentId, stream, name, default);
    }

    private static async Task ImportAsync(AccessFixture fixture, string name, params string[] codes)
    {
        var preview = await PreviewAsync(fixture, name);
        await Service(fixture).ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [.. codes] }, default);
        fixture.Context.ChangeTracker.Clear();
    }

    private static Task<CatalogCourse> CourseAsync(AccessFixture fixture, string code)
    {
        return fixture.Context.CatalogCourses.AsNoTracking()
            .Include(item => item.OutcomeSetVersions)
            .ThenInclude(item => item.Outcomes)
            .SingleAsync(item => item.Code == code);
    }

    private static async Task<string> StateAsync(AccessFixture fixture)
    {
        var courses = await fixture.Context.CatalogCourses.AsNoTracking().OrderBy(item => item.Code).ToListAsync();
        var versions = await fixture.Context.LearningOutcomeSetVersions.CountAsync();
        var outcomes = await fixture.Context.LearningOutcomes.CountAsync();
        return string.Join(";", courses.Select(item => $"{item.Code}|{item.Name}|{item.Ects}|{item.CoordinatorUsername}|{item.IsActive}|{item.UpdatedAt:O}")) + $"#{versions}#{outcomes}";
    }
}
