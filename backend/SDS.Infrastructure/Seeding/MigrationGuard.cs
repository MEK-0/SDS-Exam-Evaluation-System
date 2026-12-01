// Bekleyen migration varsa uygulamadan önce yedek alır; yedek alınamazsa migration uygulanmaz.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Backup;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Seeding;

public interface IDatabaseMigrator
{
    Task<IReadOnlyCollection<string>> GetAppliedMigrationsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyCollection<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken);

    Task MigrateAsync(CancellationToken cancellationToken);
}

public sealed class EfDatabaseMigrator(SdsDbContext dbContext) : IDatabaseMigrator
{
    public async Task<IReadOnlyCollection<string>> GetAppliedMigrationsAsync(CancellationToken cancellationToken)
    {
        return (await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
    }

    public async Task<IReadOnlyCollection<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken)
    {
        return (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
    }

    public Task MigrateAsync(CancellationToken cancellationToken)
    {
        return dbContext.Database.MigrateAsync(cancellationToken);
    }
}

public sealed class MigrationGuard(IDatabaseMigrator migrator, IDatabaseBackup backup)
{
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var pending = await migrator.GetPendingMigrationsAsync(cancellationToken);
        if (pending.Count > 0)
        {
            var applied = await migrator.GetAppliedMigrationsAsync(cancellationToken);
            if (applied.Count > 0) await CreateBackupAsync(cancellationToken);
        }

        await migrator.MigrateAsync(cancellationToken);
    }

    private async Task CreateBackupAsync(CancellationToken cancellationToken)
    {
        try
        {
            await backup.CreateAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new InvalidOperationException("Bekleyen migration uygulanmadan önce veritabanı yedeği alınamadı; migration uygulanmadı. pg_dump kurulumunu ve Backup ayarlarını kontrol edin.");
        }
    }
}
