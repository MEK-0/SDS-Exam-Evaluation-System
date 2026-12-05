// Rapor dosya biçimlerini, içerik türlerini ve güvenli dosya adını tanımlar.
using System.Text;

namespace SDS.Application.Reports;

public enum ReportFormat
{
    Xlsx,
    Pdf,
    Docx
}

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

public static class ReportFormats
{
    private const int MaximumPartLength = 40;

    public static ReportFormat Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return ReportFormat.Xlsx;
        return value.Trim().ToLowerInvariant() switch
        {
            "xlsx" => ReportFormat.Xlsx,
            "pdf" => ReportFormat.Pdf,
            "docx" => ReportFormat.Docx,
            _ => throw new ArgumentException("Geçersiz dosya biçimi. xlsx, pdf veya docx seçin.")
        };
    }

    public static string ContentType(ReportFormat format)
    {
        return format switch
        {
            ReportFormat.Pdf => "application/pdf",
            ReportFormat.Docx => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        };
    }

    public static string FileName(ReportFormat format, params string[] parts)
    {
        var name = string.Join("-", parts.Select(Slug).Where(item => item.Length > 0));
        return $"{(name.Length == 0 ? "rapor" : name)}.{format.ToString().ToLowerInvariant()}";
    }

    private static string Slug(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value)
        {
            var mapped = Ascii(character);
            if (char.IsAsciiLetterOrDigit(mapped)) builder.Append(char.ToLowerInvariant(mapped));
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
            if (builder.Length >= MaximumPartLength) break;
        }
        return builder.ToString().Trim('-');
    }

    private static char Ascii(char value)
    {
        return value switch
        {
            'ç' or 'Ç' => 'c',
            'ğ' or 'Ğ' => 'g',
            'ı' or 'İ' => 'i',
            'ö' or 'Ö' => 'o',
            'ş' or 'Ş' => 's',
            'ü' or 'Ü' => 'u',
            _ => value
        };
    }
}
