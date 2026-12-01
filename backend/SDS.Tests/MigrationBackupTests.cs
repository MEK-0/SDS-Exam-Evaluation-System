// T2-01 (K34): bekleyen migration öncesi otomatik yedek davranışını sahte yedek ve süreç çalıştırıcıyla doğrular.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using SDS.Application.Backup;
using SDS.Infrastructure.Backup;
using SDS.Infrastructure.Seeding;
using Xunit;

namespace SDS.Tests;

public sealed class MigrationBackupTests
{
    [Fact]
    public async Task T2_K34_PendingMigrationsTriggerBackupBeforeMigrate()
    {
        var log = new List<string>();
        var guard = new MigrationGuard(new FakeMigrator(log, ["m1"], ["m2"]), new FakeBackup(log));
        await guard.ApplyAsync(default);
        Assert.Equal(["backup", "migrate"], log);
    }

    [Fact]
    public async Task T2_K34_BackupFailureBlocksMigration()
    {
        var log = new List<string>();
        var guard = new MigrationGuard(new FakeMigrator(log, ["m1"], ["m2"]), new FakeBackup(log, new IOException("gizli-baglanti-dizesi")));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => guard.ApplyAsync(default));
        Assert.DoesNotContain("migrate", log);
        Assert.Contains("yedeği alınamadı", error.Message);
        Assert.DoesNotContain("gizli-baglanti-dizesi", error.Message);
    }

    [Fact]
    public async Task T2_K34_NoPendingMigrationsSkipsBackup()
    {
        var log = new List<string>();
        var guard = new MigrationGuard(new FakeMigrator(log, ["m1"], []), new FakeBackup(log));
        await guard.ApplyAsync(default);
        Assert.Equal(["migrate"], log);
    }

    [Fact]
    public async Task T2_K34_EmptyDatabaseSkipsBackup()
    {
        var log = new List<string>();
        var guard = new MigrationGuard(new FakeMigrator(log, [], ["m1", "m2"]), new FakeBackup(log));
        await guard.ApplyAsync(default);
        Assert.Equal(["migrate"], log);
    }

    [Fact]
    public async Task T2_K34_PgDumpArgumentsDoNotContainPassword()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sds-yedek-" + Guid.NewGuid());
        try
        {
            var runner = new FakeRunner(0, writeFile: true);
            var backup = new PostgresDatabaseBackup(CreateConfiguration(directory), runner);
            var path = await backup.CreateAsync(default);
            var request = Assert.IsType<ProcessRequest>(runner.Request);
            Assert.DoesNotContain(request.Arguments, item => item.Contains("s3cret-parola"));
            Assert.Equal("s3cret-parola", request.Environment["PGPASSWORD"]);
            Assert.Equal("pg_dump", request.FileName);
            Assert.Contains("sdsdb", request.Arguments);
            Assert.StartsWith(Path.GetFullPath(directory), path);
            Assert.True(File.Exists(path));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task T2_K34_PgDumpFailureThrowsTurkishMessageWithoutSecrets(int exitCode, bool writeFile)
    {
        var directory = Path.Combine(Path.GetTempPath(), "sds-yedek-" + Guid.NewGuid());
        try
        {
            var backup = new PostgresDatabaseBackup(CreateConfiguration(directory), new FakeRunner(exitCode, writeFile));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => backup.CreateAsync(default));
            Assert.StartsWith("Yedek alınamadı", error.Message);
            Assert.DoesNotContain("s3cret-parola", error.Message);
            Assert.DoesNotContain("Host=", error.Message);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task T2_K34_MissingPgDumpToolThrowsTurkishMessage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sds-yedek-" + Guid.NewGuid());
        try
        {
            var runner = new FakeRunner(0, false) { Failure = new System.ComponentModel.Win32Exception("pg_dump yok s3cret-parola") };
            var backup = new PostgresDatabaseBackup(CreateConfiguration(directory), runner);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => backup.CreateAsync(default));
            Assert.Contains("pg_dump", error.Message);
            Assert.DoesNotContain("s3cret-parola", error.Message);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static IConfiguration CreateConfiguration(string directory)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SdsDatabase"] = "Host=dbhost;Port=5433;Database=sdsdb;Username=sdsuser;Password=s3cret-parola",
            ["Backup:Directory"] = directory
        }).Build();
    }

    private sealed class FakeMigrator(List<string> log, string[] applied, string[] pending) : IDatabaseMigrator
    {
        public Task<IReadOnlyCollection<string>> GetAppliedMigrationsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>(applied);

        public Task<IReadOnlyCollection<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>(pending);

        public Task MigrateAsync(CancellationToken cancellationToken)
        {
            log.Add("migrate");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBackup(List<string> log, Exception? failure = null) : IDatabaseBackup
    {
        public Task<string> CreateAsync(CancellationToken cancellationToken)
        {
            if (failure is not null) throw failure;
            log.Add("backup");
            return Task.FromResult("yedek.dump");
        }
    }

    private sealed class FakeRunner(int exitCode, bool writeFile) : IProcessRunner
    {
        public ProcessRequest? Request { get; private set; }

        public Exception? Failure { get; init; }

        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            if (Failure is not null) throw Failure;
            if (writeFile) File.WriteAllText(request.Arguments[request.Arguments.ToList().IndexOf("--file") + 1], "yedek");
            return Task.FromResult(new ProcessResult(exitCode, string.Empty));
        }
    }
}
