// Üretim başlangıcında yedekli migration uygular ve zorunlu başlangıç verisini oluşturur.
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Seeding;

public sealed class DatabaseInitializer(
    SdsDbContext dbContext,
    MigrationGuard migrationGuard,
    OpticalTemplateSeeder opticalTemplateSeeder,
    FirstAdminSeeder firstAdminSeeder)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await migrationGuard.ApplyAsync(cancellationToken);
        await opticalTemplateSeeder.SeedAsync(cancellationToken);
        await InstitutionDefaults.EnsureDefaultDepartmentAsync(dbContext, cancellationToken);
        await firstAdminSeeder.SeedAsync(cancellationToken);
    }
}
