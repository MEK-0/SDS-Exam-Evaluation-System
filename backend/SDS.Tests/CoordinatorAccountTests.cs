// Koordinatör hesabı açma, geçici şifre teslimi ve yetki kurallarını kurgusal kişilerle doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Bologna;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class CoordinatorAccountTests
{
    private const string First = "kurgu.ornekoglu@sds.local";
    private const string Second = "hayali.sinamaci@sds.local";

    [Fact]
    public async Task Y2_10_CoordinatorAccountsCreatedWithRandomPasswordAndMustChange()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var service = Service(fixture, AccessRole.OwnDepartmentHead);

        var response = await service.CreateAccountsAsync(fixture.OwnDepartmentId, Request(First, Second), default);

        Assert.Equal(PasswordDelivery.Response, response.PasswordDelivery);
        Assert.Equal(2, response.Created.Count);
        Assert.Equal(2, response.Created.Select(item => item.TemporaryPassword).Distinct().Count());
        foreach (var account in response.Created)
        {
            var user = await fixture.Context.Users.SingleAsync(item => item.Id == account.UserId);
            Assert.True(user.MustChangePassword);
            Assert.True(user.IsActive);
            Assert.Equal(fixture.OwnDepartmentId, user.DepartmentId);
            Assert.True(account.TemporaryPassword!.Length >= 20);
            Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, account.TemporaryPassword));
        }
        var linked = await fixture.Context.CatalogCourses.Where(item => item.CoordinatorUsername == First).ToListAsync();
        var firstId = response.Created.Single(item => item.Username == First).UserId;
        Assert.Equal(2, linked.Count);
        Assert.All(linked, item => Assert.Equal(firstId, item.CoordinatorUserId));
        Assert.Equal(2, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.UserCreated));
        Assert.Empty(await service.GetMissingAsync(fixture.OwnDepartmentId, default));
    }

    [Fact]
    public async Task Y2_10_ExistingAccountIsNotModified()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var existing = await fixture.AddUserAsync("kurgu.ornekoglu", fixture.OtherDepartmentId);
        var service = Service(fixture, AccessRole.OwnDepartmentHead);

        var missing = await service.GetMissingAsync(fixture.OwnDepartmentId, default);
        var response = await service.CreateAccountsAsync(fixture.OwnDepartmentId, Request(First), default);

        Assert.Equal(Second, Assert.Single(missing).Username);
        Assert.Empty(response.Created);
        Assert.Equal(First, Assert.Single(response.LinkedExisting));
        Assert.Equal(2, response.LinkedCourseCount);
        fixture.Context.ChangeTracker.Clear();
        var after = await fixture.Context.Users.SingleAsync(item => item.Id == existing.Id);
        Assert.Equal("x", after.PasswordHash);
        Assert.False(after.MustChangePassword);
        Assert.Equal(fixture.OtherDepartmentId, after.DepartmentId);
        Assert.Equal(1, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.CoordinatorLinked));
    }

    [Fact]
    public async Task Y2_10_PasswordNeverStoredOrAudited()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);

        var response = await Service(fixture, AccessRole.OwnDepartmentHead).CreateAccountsAsync(fixture.OwnDepartmentId, Request(First), default);

        var password = Assert.Single(response.Created).TemporaryPassword!;
        var users = await fixture.Context.Users.AsNoTracking().ToListAsync();
        var audits = await fixture.Context.AuditEntries.AsNoTracking().ToListAsync();
        Assert.DoesNotContain(users, item => item.PasswordHash.Contains(password, StringComparison.Ordinal));
        Assert.DoesNotContain(audits, item => $"{item.OldValue}|{item.NewValue}|{item.Reason}".Contains(password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Y2_10_CannotCreateAccountInOtherDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var userCount = await fixture.Context.Users.CountAsync();

        foreach (var role in new[] { AccessRole.OtherDepartmentHead, AccessRole.ForeignDean, AccessRole.Responsible, AccessRole.NoRole })
        {
            var service = Service(fixture, role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetMissingAsync(fixture.OwnDepartmentId, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAccountsAsync(fixture.OwnDepartmentId, Request(First), default));
        }
        Assert.Equal(userCount, await fixture.Context.Users.CountAsync());
    }

    [Fact]
    public async Task Y2_10_UnknownCoordinatorIsRejected()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var userCount = await fixture.Context.Users.CountAsync();
        var service = Service(fixture, AccessRole.OwnDepartmentHead);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAccountsAsync(fixture.OwnDepartmentId, Request(First, "listede.yok@sds.local"), default));

        Assert.Equal(userCount, await fixture.Context.Users.CountAsync());
    }

    [Fact]
    public async Task Y2_10_DevelopmentWritesPasswordsOnlyToFile()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var directory = Directory.CreateTempSubdirectory("sds-sifre-");
        var path = Path.Combine(directory.FullName, "sifreler.md");
        var options = new CredentialOptions { IsDevelopment = true, PasswordFilePath = path };

        var response = await Service(fixture, AccessRole.OwnDepartmentHead, options).CreateAccountsAsync(fixture.OwnDepartmentId, Request(First, Second), default);

        Assert.Equal(PasswordDelivery.File, response.PasswordDelivery);
        Assert.All(response.Created, item => Assert.Null(item.TemporaryPassword));
        var lines = await File.ReadAllLinesAsync(path);
        foreach (var account in response.Created)
        {
            var line = Assert.Single(lines, item => item.Contains(account.Username, StringComparison.Ordinal));
            var password = line.Split('`')[1];
            var user = await fixture.Context.Users.SingleAsync(item => item.Id == account.UserId);
            Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, password));
        }
        directory.Delete(true);
    }

    [Fact]
    public async Task Y2_10_UnwritablePasswordFileCreatesNoAccount()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await AddCoordinatorCoursesAsync(fixture);
        var userCount = await fixture.Context.Users.CountAsync();
        var directory = Directory.CreateTempSubdirectory("sds-sifre-");
        var options = new CredentialOptions { IsDevelopment = true, PasswordFilePath = directory.FullName };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(fixture, AccessRole.OwnDepartmentHead, options)
            .CreateAccountsAsync(fixture.OwnDepartmentId, Request(First), default));

        fixture.Context.ChangeTracker.Clear();
        Assert.Equal(userCount, await fixture.Context.Users.CountAsync());
        Assert.Equal(0, await fixture.Context.CatalogCourses.CountAsync(item => item.CoordinatorUserId != null));
        Assert.Equal(0, await fixture.Context.AuditEntries.CountAsync());
        directory.Delete(true);
    }

    [Fact]
    public async Task Y2_31_PreviewListsCoordinatorsWithoutAccount()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await fixture.AddUserAsync("hayali.sinamaci", fixture.OwnDepartmentId);
        var role = AccessRole.OwnDepartmentHead;
        var import = new BolognaImportService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)), new FakeLiveBolognaSource(), new BolognaOptions { DepartmentName = InstitutionDefaults.DepartmentName });

        var preview = await import.PreviewFromFileAsync(fixture.OwnDepartmentId, BolognaFixtures.Open("v1.json"), "v1.json", default);

        var missing = Assert.Single(preview.MissingCoordinators);
        Assert.Equal(First, missing.Username);
        Assert.Equal("Kurgu Örnekoğlu", missing.DisplayName);
        Assert.Equal(["3301151", "3301853"], missing.CourseCodes);
    }

    [Theory]
    [InlineData(null, "PROF. DR. KURGU ÖRNEKOĞLU", "kurgu.ornekoglu@sds.local")]
    [InlineData("Kurgu.Ornekoglu@sds.local", null, "kurgu.ornekoglu@sds.local")]
    [InlineData("kurgu@baska.test", "Kurgu Örnekoğlu", null)]
    [InlineData("@sds.local", null, null)]
    [InlineData(null, null, null)]
    public void Y2_10_UsernameIsResolvedFromSource(string? username, string? name, string? expected)
    {
        Assert.Equal(expected, CoordinatorNames.ResolveUsername(username, name));
    }

    private static CreateCoordinatorAccountsRequest Request(params string[] usernames) => new() { Usernames = usernames.ToList() };

    private static CoordinatorAccountService Service(AccessFixture fixture, AccessRole role, CredentialOptions? options = null)
    {
        var credentials = options ?? new CredentialOptions();
        return new CoordinatorAccountService(fixture.Context, fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)), new TemporaryPasswordFile(credentials), credentials);
    }

    private static async Task AddCoordinatorCoursesAsync(AccessFixture fixture)
    {
        foreach (var (code, username, name) in new[] { ("KOR101", First, "Kurgu Örnekoğlu"), ("KOR102", First, "Kurgu Örnekoğlu"), ("KOR201", Second, "Hayali Sınamacı") })
        {
            var course = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, code);
            course.CoordinatorUsername = username;
            course.CoordinatorName = name;
        }
        await fixture.Context.SaveChangesAsync();
    }
}
