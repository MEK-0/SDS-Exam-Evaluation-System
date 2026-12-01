// pg_dump ile PostgreSQL veritabanının zaman damgalı yedeğini alır; parola yalnızca ortam değişkeniyle iletilir.
using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;
using SDS.Application.Backup;

namespace SDS.Infrastructure.Backup;

public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment);

public sealed record ProcessResult(int ExitCode, string StandardError);

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken);
}

public sealed class SystemProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(request.FileName)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        foreach (var argument in request.Arguments) startInfo.ArgumentList.Add(argument);
        foreach (var pair in request.Environment) startInfo.Environment[pair.Key] = pair.Value;
        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        await outputTask;
        return new ProcessResult(process.ExitCode, await errorTask);
    }
}

public sealed class PostgresDatabaseBackup(IConfiguration configuration, IProcessRunner processRunner) : IDatabaseBackup
{
    public async Task<string> CreateAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("SdsDatabase")
            ?? throw new InvalidOperationException("Yedek alınamadı: veritabanı bağlantı ayarı bulunamadı.");
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var directory = configuration["Backup:Directory"];
        if (string.IsNullOrWhiteSpace(directory)) directory = "backups";
        var pgDumpPath = configuration["Backup:PgDumpPath"];
        if (string.IsNullOrWhiteSpace(pgDumpPath)) pgDumpPath = "pg_dump";
        Directory.CreateDirectory(directory);
        var filePath = Path.GetFullPath(Path.Combine(directory, $"sds-{DateTime.UtcNow:yyyyMMdd-HHmmss}.dump"));
        var arguments = new List<string>
        {
            "--host", builder.Host ?? "localhost",
            "--port", builder.Port.ToString(),
            "--username", builder.Username ?? string.Empty,
            "--dbname", builder.Database ?? string.Empty,
            "--format", "custom",
            "--file", filePath
        };
        var environment = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(builder.Password)) environment["PGPASSWORD"] = builder.Password;
        ProcessResult result;
        try
        {
            result = await processRunner.RunAsync(new ProcessRequest(pgDumpPath, arguments, environment), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new InvalidOperationException("Yedek alınamadı: pg_dump çalıştırılamadı. pg_dump kurulu olmalı ya da Backup:PgDumpPath doğru ayarlanmalıdır.");
        }

        if (result.ExitCode != 0) throw new InvalidOperationException($"Yedek alınamadı: pg_dump hata kodu {result.ExitCode} ile sonlandı.");
        if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0) throw new InvalidOperationException("Yedek alınamadı: yedek dosyası oluşmadı ya da boş.");
        return filePath;
    }
}
