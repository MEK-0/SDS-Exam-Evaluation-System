// Geliştirme ortamındaki geçici şifreleri yapılandırılmış yerel dosyanın sonuna ekler.
using System.Globalization;
using System.Text;
using SDS.Application.Coordinators;

namespace SDS.Infrastructure.Services;

public sealed class TemporaryPasswordFile(CredentialOptions options) : ITemporaryPasswordFile
{
    private const string Failure = "Geçici şifreler dosyaya yazılamadı; hiçbir hesap oluşturulmadı.";
    private const string Header = "| Tarih (UTC) | Kullanıcı adı | Geçici şifre |\n| --- | --- | --- |\n";

    public async Task AppendAsync(IReadOnlyCollection<TemporaryCredential> credentials, CancellationToken cancellationToken)
    {
        var path = options.PasswordFilePath;
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException($"{Failure} Dosya yolu yapılandırılmamış.");
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (directory is not null) Directory.CreateDirectory(directory);
            var text = new StringBuilder(File.Exists(path) ? string.Empty : Header);
            var date = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            foreach (var credential in credentials) text.Append($"| {date} | {credential.Username} | `{credential.Password}` |\n");
            var streamOptions = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using var writer = new StreamWriter(path, new UTF8Encoding(false), streamOptions);
            await writer.WriteAsync(text, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException(Failure, exception);
        }
    }
}
