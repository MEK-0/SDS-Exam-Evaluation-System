// Geliştirme seed akışını kurgusal Bologna kopyasıyla, istisna hesabı ve yeniden çalıştırma kurallarıyla doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SDS.Application.Bologna;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BolognaDevelopmentSeedTests
{
    private const string DemoPassword = "Demo.Parola.12345";
    private const string ExceptionUser = "kurgu.ornekoglu@sds.local";
    private const string RandomUser = "hayali.sinamaci@sds.local";
    private const string ExceptionPassword = "Kurgu.Yerel.Parola1";

    [Fact]
    public async Task K21_SeedImportsCatalogCreatesAccountsAndOpensTermCourses()
    {
        await using var setup = await SeedSetup.CreateAsync();

        await setup.SeedAsync();

        var department = await setup.Context.Departments.SingleAsync(item => item.Name == "Bilgisayar Mühendisliği");
        Assert.Equal(3, await setup.Context.CatalogCourses.CountAsync(item => item.DepartmentId == department.Id));
        var courses = await setup.Context.Courses.Include(item => item.Staff).Where(item => item.DepartmentId == department.Id).ToListAsync();
        Assert.Equal(["3301151", "3301152"], courses.Select(item => item.Code).OrderBy(item => item));
        Assert.All(courses, item => Assert.Single(item.Staff));
        var head = await setup.Context.Users.Include(item => item.RoleAssignments).SingleAsync(item => item.Username == "department.head@sds.local");
        Assert.Equal(2, head.RoleAssignments.Count(item => item.Role == ManagementRole.DepartmentHead));
        Assert.Contains(head.RoleAssignments, item => item.DepartmentId == department.Id);
        var coordinators = await setup.Context.Users.Where(item => item.Username == ExceptionUser || item.Username == RandomUser).ToListAsync();
        Assert.Equal(2, coordinators.Count);
        Assert.All(coordinators, item => Assert.True(item.MustChangePassword));
        Assert.All(coordinators, item => Assert.Equal(department.Id, item.DepartmentId));
        var file = await File.ReadAllTextAsync(setup.PasswordPath);
        Assert.Contains(ExceptionUser, file, StringComparison.Ordinal);
        Assert.Contains(RandomUser, file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task K37_ExceptionAccountUsesConfiguredPasswordWithoutForcedChange()
    {
        await using var setup = await SeedSetup.CreateAsync(exceptionUsername: ExceptionUser, exceptionPassword: ExceptionPassword);

        await setup.SeedAsync();

        var user = await setup.Context.Users.SingleAsync(item => item.Username == ExceptionUser);
        Assert.False(user.MustChangePassword);
        Assert.True(Verifies(user, ExceptionPassword));
        Assert.True((await setup.Context.Users.SingleAsync(item => item.Username == RandomUser)).MustChangePassword);
        var file = await File.ReadAllTextAsync(setup.PasswordPath);
        Assert.DoesNotContain(ExceptionUser, file, StringComparison.Ordinal);
        Assert.DoesNotContain(ExceptionPassword, file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task K37_RestartDoesNotChangeExistingCoordinatorPasswordsOrDuplicateData()
    {
        await using var setup = await SeedSetup.CreateAsync(resetPasswords: true);
        await setup.SeedAsync();
        var hashes = await setup.CoordinatorHashesAsync();
        var counts = await setup.CountsAsync();
        var file = await File.ReadAllTextAsync(setup.PasswordPath);

        await setup.SeedAsync();

        Assert.Equal(hashes, await setup.CoordinatorHashesAsync());
        Assert.Equal(counts, await setup.CountsAsync());
        Assert.Equal(file, await File.ReadAllTextAsync(setup.PasswordPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task K37_PinnedAccountPasswordIsRestoredOnlyWhenResetIsRequested(bool resetPasswords)
    {
        await using var setup = await SeedSetup.CreateAsync(exceptionUsername: ExceptionUser, exceptionPassword: ExceptionPassword, resetPasswords: resetPasswords);
        await setup.SeedAsync();
        var user = await setup.Context.Users.SingleAsync(item => item.Username == ExceptionUser);
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Gecici.Parola.98765");
        user.MustChangePassword = true;
        await setup.Context.SaveChangesAsync();
        var otherHash = (await setup.Context.Users.SingleAsync(item => item.Username == RandomUser)).PasswordHash;

        await setup.SeedAsync();

        Assert.Equal(resetPasswords, Verifies(user, ExceptionPassword));
        Assert.Equal(!resetPasswords, user.MustChangePassword);
        Assert.Equal(otherHash, (await setup.Context.Users.SingleAsync(item => item.Username == RandomUser)).PasswordHash);
    }

    [Fact]
    public async Task K35_SeedExceptionOnlyInDevelopment()
    {
        await using var setup = await SeedSetup.CreateAsync(isDevelopment: false, exceptionUsername: ExceptionUser, exceptionPassword: ExceptionPassword);

        await setup.SeedAsync();

        Assert.False(await setup.Context.Users.AnyAsync(item => item.Username == ExceptionUser || item.Username == RandomUser));
        Assert.False(await setup.Context.Departments.AnyAsync(item => item.Name == "Bilgisayar Mühendisliği"));
        Assert.False(File.Exists(setup.PasswordPath));
    }

    [Fact]
    public async Task Y1_1_SeedWithoutSnapshotSucceeds()
    {
        await using var setup = await SeedSetup.CreateAsync(snapshotPath: Path.Combine(Path.GetTempPath(), "sds-olmayan-kopya.json"));

        await setup.SeedAsync();

        var department = await setup.Context.Departments.SingleAsync(item => item.Name == "Bilgisayar Mühendisliği");
        Assert.False(await setup.Context.CatalogCourses.AnyAsync(item => item.DepartmentId == department.Id));
        Assert.True(await setup.Context.RoleAssignments.AnyAsync(item => item.DepartmentId == department.Id && item.Role == ManagementRole.DepartmentHead));
        Assert.Equal(5, await setup.Context.Users.CountAsync());
        Assert.False(File.Exists(setup.PasswordPath));
    }

    [Fact]
    public async Task K37_UnwritablePasswordFileLeavesNoCoordinatorAccount()
    {
        await using var setup = await SeedSetup.CreateAsync(passwordPathIsDirectory: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.SeedAsync());

        setup.Context.ChangeTracker.Clear();
        Assert.False(await setup.Context.Users.AnyAsync(item => item.Username == ExceptionUser || item.Username == RandomUser));
    }

    [Fact]
    public void K37_DefaultPathsApplyOnlyInDevelopment()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SdsDatabase"] = "Host=test",
            ["Bologna:SnapshotPath"] = "",
            ["Credentials:PasswordFile"] = "yerel/sifreler.md"
        }).Build();
        var root = Path.Combine(Path.GetTempPath(), "sds", "backend", "SDS.Api");

        using var development = new ServiceCollection().AddInfrastructure(configuration, true, root).BuildServiceProvider();
        using var production = new ServiceCollection().AddInfrastructure(configuration, false, root).BuildServiceProvider();

        Assert.EndsWith(Path.Combine("test-data", "bologna", "bologna-bilgisayar-muhendisligi.json"), development.GetRequiredService<BolognaOptions>().SnapshotPath);
        Assert.Equal(Path.Combine(root, "yerel", "sifreler.md"), development.GetRequiredService<CredentialOptions>().PasswordFilePath);
        Assert.True(development.GetRequiredService<CredentialOptions>().IsDevelopment);
        Assert.Null(production.GetRequiredService<BolognaOptions>().SnapshotPath);
        Assert.False(production.GetRequiredService<CredentialOptions>().IsDevelopment);
    }

    private static bool Verifies(User user, string password)
    {
        return new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    private sealed class NoUser : ICurrentUser
    {
        public CurrentUser Get() => new(null, null, []);
    }

    private sealed class SeedSetup(SqliteConnection connection, SdsDbContext context, DevelopmentSeeder seeder, DirectoryInfo directory, string passwordPath) : IAsyncDisposable
    {
        public SdsDbContext Context { get; } = context;
        public string PasswordPath { get; } = passwordPath;

        public static async Task<SeedSetup> CreateAsync(
            bool isDevelopment = true,
            string? exceptionUsername = null,
            string? exceptionPassword = null,
            string? snapshotPath = null,
            bool resetPasswords = false,
            bool passwordPathIsDirectory = false)
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
            await context.Database.EnsureCreatedAsync();
            var directory = Directory.CreateTempSubdirectory("sds-seed-");
            var passwordPath = passwordPathIsDirectory ? directory.FullName : Path.Combine(directory.FullName, "sifreler.md");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:AdminPassword"] = DemoPassword,
                ["Seed:AdminInstructorPassword"] = DemoPassword,
                ["Seed:InstructorPassword"] = DemoPassword,
                ["Seed:ResetPasswords"] = resetPasswords.ToString(),
                ["Seed:PinnedAccountUsername"] = exceptionUsername,
                ["Seed:PinnedAccountPassword"] = exceptionPassword
            }).Build();
            var bologna = new BolognaOptions { SnapshotPath = snapshotPath ?? BolognaFixtures.PathOf("v1.json") };
            var credentials = new CredentialOptions { IsDevelopment = isDevelopment, PasswordFilePath = passwordPath };
            var bolognaSeeder = new BolognaDevelopmentSeeder(context, configuration, bologna, credentials, new TemporaryPasswordFile(credentials), new AuditLog(context, new NoUser()));
            var seeder = new DevelopmentSeeder(context, configuration, new OpticalTemplateSeeder(context), bolognaSeeder);
            return new SeedSetup(connection, context, seeder, directory, passwordPath);
        }

        public Task SeedAsync() => seeder.SeedDataAsync(default);

        public async Task<List<string>> CoordinatorHashesAsync()
        {
            return await Context.Users.AsNoTracking()
                .Where(item => item.Username == ExceptionUser || item.Username == RandomUser)
                .OrderBy(item => item.Username)
                .Select(item => item.PasswordHash)
                .ToListAsync();
        }

        public async Task<int[]> CountsAsync()
        {
            return
            [
                await Context.Users.CountAsync(),
                await Context.RoleAssignments.CountAsync(),
                await Context.CatalogCourses.CountAsync(),
                await Context.LearningOutcomeSetVersions.CountAsync(),
                await Context.Courses.CountAsync(),
                await Context.CourseStaff.CountAsync(),
                await Context.AuditEntries.CountAsync()
            ];
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
            directory.Delete(true);
        }
    }
}
