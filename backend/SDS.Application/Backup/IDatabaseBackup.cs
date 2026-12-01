// Migration öncesi veritabanı yedeği alan hizmetin sözleşmesini tanımlar.
namespace SDS.Application.Backup;

public interface IDatabaseBackup
{
    Task<string> CreateAsync(CancellationToken cancellationToken);
}
