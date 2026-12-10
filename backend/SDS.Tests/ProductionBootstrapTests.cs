// T7a-01: üretim açılışında ilk yönetici, yer tutucu reddi ve demo verisinin oluşmaması davranışlarını doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SDS.Api.Security;
using SDS.Application.Backup;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ProductionBootstrapTests
{
    private const string Username = "ilk.yonetici@example.test";
    private static readonly string Password = "Sds-" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task K37_FirstAdminIsSystemAdminWithHashedPasswordAuditAndNoPasswordInLog()
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap("  Ilk.Yonetici@Example.Test ", Password));

        await setup.InitializeAsync();

        var user = Assert.Single(await setup.Context.Users.AsNoTracking().ToListAsync());
        Assert.Equal(Username, user.Username);
        Assert.True(user.IsActive);
        Assert.True(user.MustChangePassword);
        Assert.NotEqual(Password, user.PasswordHash);
        Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, Password));
        var assignment = Assert.Single(await setup.Context.RoleAssignments.AsNoTracking().ToListAsync());
        Assert.Equal(ManagementRole.SystemAdmin, assignment.Role);
        Assert.Null(assignment.FacultyId);
        Assert.Null(assignment.DepartmentId);
        Assert.Equal(user.Id, assignment.UserId);
        var entries = await setup.Context.AuditEntries.AsNoTracking().ToListAsync();
        Assert.Contains(entries, item => item.Action == AuditActions.UserCreated && item.TargetId == user.Id);
        Assert.Contains(entries, item => item.Action == AuditActions.SystemAdminGranted && item.TargetId == user.Id);
        Assert.DoesNotContain(entries, item => item.Action == AuditActions.DeanGranted);
        Assert.DoesNotContain(entries, item => $"{item.OldValue}{item.NewValue}{item.Reason}".Contains(Password, StringComparison.Ordinal));
        Assert.NotEmpty(setup.Log);
        Assert.DoesNotContain(setup.Log, line => line.Contains(Password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task K37_ExistingUserBlocksBootstrapAndKeepsPasswordAndRoles()
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap(Username, Password));
        var existing = new User { Id = Guid.NewGuid(), Username = Username, DisplayName = "Mevcut", PasswordHash = "mevcut-hash", CreatedAt = DateTime.UtcNow };
        setup.Context.Users.Add(existing);
        await setup.Context.SaveChangesAsync();

        await setup.InitializeAsync();

        var user = Assert.Single(await setup.Context.Users.AsNoTracking().ToListAsync());
        Assert.Equal("mevcut-hash", user.PasswordHash);
        Assert.False(user.MustChangePassword);
        Assert.Empty(await setup.Context.RoleAssignments.ToListAsync());
        Assert.Empty(await setup.Context.AuditEntries.ToListAsync());
    }

    [Fact]
    public async Task K37_ExistingUserAllowsStartWithoutBootstrapValues()
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap(null, null));
        setup.Context.Users.Add(new User { Id = Guid.NewGuid(), Username = "mevcut@example.test", DisplayName = "Mevcut", PasswordHash = "x", CreatedAt = DateTime.UtcNow });
        await setup.Context.SaveChangesAsync();

        await setup.InitializeAsync();

        Assert.Equal(1, await setup.Context.Users.CountAsync());
    }

    [Theory]
    [InlineData(null, "uzun-ve-yeterli-sifre-1")]
    [InlineData("ilk.yonetici@example.test", null)]
    [InlineData("ilk.yonetici@example.test", "")]
    [InlineData("ilk.yonetici@example.test", "kisa-sifre1")]
    [InlineData("ilk.yonetici@example.test", "yerel-admin-parolasi-degistirilmeli")]
    [InlineData("ilk.yonetici@example.test", "yerel_gelistirme_sifresi")]
    [InlineData("yonetici", "uzun-ve-yeterli-sifre-1")]
    [InlineData("yönetici@example.test", "uzun-ve-yeterli-sifre-1")]
    public async Task K37_InvalidBootstrapStopsStartupWithoutLeakingPassword(string? username, string? password)
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap(username, password));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(setup.InitializeAsync);

        Assert.Contains("Bootstrap__Admin", error.Message);
        if (!string.IsNullOrEmpty(password)) Assert.DoesNotContain(password, error.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await setup.Context.Users.CountAsync());
        Assert.Equal(0, await setup.Context.RoleAssignments.CountAsync());
    }

    [Fact]
    public async Task K37_TwelveCharacterPasswordIsAccepted()
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap(Username, "on-iki-karak"));

        await setup.InitializeAsync();

        Assert.Equal(1, await setup.Context.Users.CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("yerel-gelistirme-icin-en-az-32-karakterlik-anahtar")]
    [InlineData("<en-az-32-karakterlik-yerel-anahtar>")]
    [InlineData("bu-anahtar-mutlaka-degistirilmeli-0123456789")]
    public void K34_PlaceholderJwtKeyIsRejected(string? key)
    {
        var configuration = Configuration(new Dictionary<string, string?> { ["Jwt:Key"] = key });

        var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.EnsureSafe(configuration));

        Assert.Contains("Jwt:Key", error.Message);
        if (!string.IsNullOrEmpty(key)) Assert.DoesNotContain(key, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void K34_RandomJwtKeyIsAccepted()
    {
        var key = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var configuration = Configuration(new Dictionary<string, string?> { ["Jwt:Key"] = key });

        var error = Record.Exception(() => ProductionConfiguration.EnsureSafe(configuration));

        Assert.Null(error);
    }

    [Fact]
    public async Task K37_SeedSettingsCreateNoDemoDataOutsideDevelopment()
    {
        var directory = Directory.CreateTempSubdirectory("sds-bootstrap-");
        try
        {
            var passwordPath = Path.Combine(directory.FullName, "sifreler.md");
            var values = Bootstrap(Username, Password);
            values["Seed:AdminPassword"] = Password;
            values["Seed:AdminInstructorPassword"] = Password;
            values["Seed:InstructorPassword"] = Password;
            values["Seed:ResetPasswords"] = "true";
            values["Seed:PinnedAccountUsername"] = "ornek.koordinator@example.test";
            values["Seed:PinnedAccountPassword"] = Password;
            values["Credentials:PasswordFile"] = passwordPath;
            await using var setup = await BootstrapSetup.CreateAsync(values);

            await setup.InitializeAsync();

            var user = Assert.Single(await setup.Context.Users.AsNoTracking().ToListAsync());
            Assert.Equal(Username, user.Username);
            Assert.True(user.MustChangePassword);
            Assert.Equal(0, await setup.Context.Courses.CountAsync());
            Assert.Equal(0, await setup.Context.Exams.CountAsync());
            Assert.Equal(0, await setup.Context.AcademicYears.CountAsync());
            Assert.False(File.Exists(passwordPath));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task Y6_14_SystemAdminCreatesDeanWhoOpensAcademicYearAndTermFromEmptyDatabase()
    {
        await using var setup = await BootstrapSetup.CreateAsync(Bootstrap(Username, Password));
        await setup.InitializeAsync();
        var admin = await setup.Context.Users.AsNoTracking().SingleAsync();
        var adminUser = new FixedUser(admin.Id);
        var faculty = await setup.Context.Faculties.SingleAsync(item => item.Name == InstitutionDefaults.FacultyName);
        var systemService = new SystemAdminService(setup.Context, new AccessPolicy(setup.Context, adminUser), new AuditLog(setup.Context, adminUser), new FakeAiClient(), GeminiSettings.From(new ConfigurationBuilder().Build()));
        var created = await systemService.CreateAccountAsync(new SDS.Application.SystemAdministration.CreateSystemAccountRequest { FirstName = "Ilk", LastName = "Dekan", Username = "dekan@example.test", Role = SDS.Application.SystemAdministration.SystemAccountRole.Dean, FacultyId = faculty.Id }, default);
        var currentUser = new FixedUser(created.User.Id);
        var service = new OrganizationService(setup.Context, currentUser, new AccessPolicy(setup.Context, currentUser), new AuditLog(setup.Context, currentUser));

        var year = await service.CreateAcademicYearAsync(new CreateAcademicYearRequest { Name = "2026-2027", IsActive = true }, default);
        var term = await service.CreateTermAsync(new CreateTermRequest { AcademicYearId = year.Id, Season = TermSeason.Fall }, default);

        Assert.NotNull(term);
        Assert.Equal(TermStatus.Open, term.Status);
        Assert.Equal(1, await setup.Context.Terms.CountAsync());
    }

    [Fact]
    public void Y6_14_ProductionServicesResolveDatabaseInitializer()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(new Dictionary<string, string?> { ["ConnectionStrings:SdsDatabase"] = "Host=localhost;Database=sds;Username=sds" });
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ICurrentUser>(new FixedUser(null));
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<DatabaseInitializer>());
    }

    [Fact]
    public async Task K37_BlankDevelopmentSeedPasswordIsRejected()
    {
        await using var setup = await BootstrapSetup.CreateAsync(new Dictionary<string, string?>());
        var configuration = Configuration(new Dictionary<string, string?> { ["Seed:AdminPassword"] = "" });
        var seeder = new DevelopmentSeeder(setup.Context, configuration, new OpticalTemplateSeeder(setup.Context));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedDataAsync(default));

        Assert.Contains("Seed:AdminPassword", error.Message);
        Assert.Equal(0, await setup.Context.Users.CountAsync());
    }

    private static Dictionary<string, string?> Bootstrap(string? username, string? password) => new()
    {
        ["Bootstrap:AdminUsername"] = username,
        ["Bootstrap:AdminPassword"] = password
    };

    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private sealed class FixedUser(Guid? id) : ICurrentUser
    {
        public CurrentUser Get() => new(id, null, []);
    }

    private sealed class NoPendingMigrator : IDatabaseMigrator
    {
        public Task<IReadOnlyCollection<string>> GetAppliedMigrationsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>(["mevcut"]);

        public Task<IReadOnlyCollection<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>([]);

        public Task MigrateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class UnusedBackup : IDatabaseBackup
    {
        public Task<string> CreateAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("Bu testte yedek beklenmez.");
    }

    private sealed class BootstrapSetup(SqliteConnection connection, SdsDbContext context, IConfiguration configuration, List<string> log) : IAsyncDisposable
    {
        public SdsDbContext Context { get; } = context;
        public List<string> Log { get; } = log;

        public static async Task<BootstrapSetup> CreateAsync(Dictionary<string, string?> values)
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var log = new List<string>();
            var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).LogTo(log.Add).Options);
            await context.Database.EnsureCreatedAsync();
            return new BootstrapSetup(connection, context, Configuration(values), log);
        }

        public Task InitializeAsync()
        {
            var initializer = new DatabaseInitializer(
                Context,
                new MigrationGuard(new NoPendingMigrator(), new UnusedBackup()),
                new OpticalTemplateSeeder(Context),
                new FirstAdminSeeder(Context, configuration, new AuditLog(Context, new FixedUser(null))));
            return initializer.InitializeAsync(default);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
