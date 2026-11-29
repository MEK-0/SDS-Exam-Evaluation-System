// Y2_25: Yardımcı aday aramasının yetkisini, süzgeçlerini ve yalnız herkese açık alanları döndürdüğünü doğrular.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SDS.Application.Courses;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class AssistantCandidateSearchTests
{
    private static CourseService Courses(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

    [Theory]
    [InlineData(AccessRole.Responsible, true)]
    [InlineData(AccessRole.Assistant, false)]
    [InlineData(AccessRole.NonStaffInstructor, false)]
    [InlineData(AccessRole.OtherDepartmentHead, false)]
    [InlineData(AccessRole.NoRole, false)]
    public async Task Y2_25_CandidateSearchRequiresManageStaffPermission(AccessRole role, bool allowed)
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var result = await Courses(fixture, role).SearchAssistantCandidatesAsync(fixture.CourseId, "yeni", default);

        Assert.Equal(allowed, result is not null);
    }

    [Fact]
    public async Task Y2_25_CandidateSearchExcludesExistingStaff()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var result = await Courses(fixture, AccessRole.Responsible).SearchAssistantCandidatesAsync(fixture.CourseId, "YENI", default);

        Assert.NotNull(result);
        Assert.DoesNotContain(result!, item => item.Id == fixture.NewcomerId);
        Assert.Contains(result!, item => item.Id == fixture.SecondNewcomerId);
        var staffSearch = await Courses(fixture, AccessRole.Responsible).SearchAssistantCandidatesAsync(fixture.CourseId, "responsible", default);
        Assert.Empty(staffSearch!);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("ye")]
    [InlineData("  ye ")]
    public async Task Y2_25_CandidateSearchNeedsThreeCharacters(string? search)
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var result = await Courses(fixture, AccessRole.Responsible).SearchAssistantCandidatesAsync(fixture.CourseId, search, default);

        Assert.NotNull(result);
        Assert.Empty(result!);
    }

    [Fact]
    public async Task Y2_25_CandidateSearchReturnsOnlyPublicFields()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        for (var index = 0; index < 12; index++) await fixture.AddUserAsync("aday" + index.ToString("D2"), fixture.OwnDepartmentId);

        var result = await Courses(fixture, AccessRole.Responsible).SearchAssistantCandidatesAsync(fixture.CourseId, "aday", default);

        Assert.Equal(10, result!.Count);
        Assert.Equal(result.Select(item => item.DisplayName).OrderBy(name => name).ToList(), result.Select(item => item.DisplayName).ToList());
        var properties = typeof(AssistantCandidateResponse).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(item => item.Name).Order().ToArray();
        Assert.Equal(new[] { "DepartmentName", "DisplayName", "Id", "Username" }, properties);
        Assert.All(result, item => Assert.False(string.IsNullOrEmpty(item.DepartmentName)));
    }

    [Fact]
    public async Task Y2_25_CandidateSearchExcludesInactiveUsers()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var inactive = await fixture.AddUserAsync("pasifaday", fixture.OwnDepartmentId);
        inactive.IsActive = false;
        await fixture.Context.SaveChangesAsync();

        var result = await Courses(fixture, AccessRole.Responsible).SearchAssistantCandidatesAsync(fixture.CourseId, "pasifaday", default);

        Assert.Empty(result!);
    }
}
