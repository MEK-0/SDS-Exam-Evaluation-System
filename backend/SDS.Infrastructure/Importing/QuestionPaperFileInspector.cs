// Yüklenen soru kâğıdının uzantı, boyut ve içerik imzasını doğrular; sıkıştırma bombası gibi kötü girdileri reddeder.
using System.IO.Compression;
using System.Text;
using System.Xml;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Importing;

public static class QuestionPaperFileInspector
{
    public const int MaximumFileSize = 10 * 1024 * 1024;
    private const int MaximumZipEntryCount = 1000;
    private const long MaximumZipExpandedSize = 30 * 1024 * 1024;
    public const long MaximumPdfExpandedSize = 100 * 1024 * 1024;
    private const int MaximumXmlDepth = 100;
    public const string TooLargeContentMessage = "Dosya açıldığında izin verilen boyutu aşıyor; yüklenmedi.";
    private const string UnverifiableWordMessage = "Word dosyası bozuk ya da desteklenmeyen yapıda; güvenlik denetimi tamamlanamadığı için ayrıştırılamadı.";

    public static QuestionPaperFormat Inspect(byte[] content, string fileName)
    {
        if (content.Length == 0) throw new ArgumentException("Soru dosyası boş bırakılamaz.");
        if (content.Length > MaximumFileSize) throw new ArgumentException("Soru dosyası boyutu 10 MB sınırını aşamaz.");
        var extension = Path.GetExtension(fileName);
        if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            if (!content.AsSpan().StartsWith("%PDF-"u8)) throw new ArgumentException("Dosya içeriği PDF biçiminde değil.");
            EnsurePdfStreamsAreBounded(content);
            return QuestionPaperFormat.Pdf;
        }

        if (!string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Soru dosyası yalnızca .pdf veya .docx uzantılı olabilir.");
        if (IsCompoundFile(content) && content.AsSpan().IndexOf(Encoding.Unicode.GetBytes("EncryptedPackage")) >= 0) return QuestionPaperFormat.Docx;
        if (!content.AsSpan().StartsWith("PK\u0003\u0004"u8)) throw new ArgumentException("Dosya içeriği Word (.docx) biçiminde değil.");
        var violation = AuditArchive(content).Violation;
        if (violation is not null) throw new ArgumentException(violation);
        return QuestionPaperFormat.Docx;
    }

    public static bool IsCompoundFile(byte[] content) => content.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 });

    public static string? FindArchiveProblem(byte[] content)
    {
        var audit = AuditArchive(content);
        return audit.Violation ?? audit.Unverifiable;
    }

    private static ArchiveAudit AuditArchive(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count > MaximumZipEntryCount) return new ArchiveAudit(TooLargeContentMessage, null);
            if (archive.Entries.All(item => item.FullName != "word/document.xml")) return new ArchiveAudit("Dosya içeriği Word (.docx) biçiminde değil.", null);
            long total = 0;
            var buffer = new byte[81920];
            foreach (var entry in archive.Entries)
            {
                using var expanded = new MemoryStream();
                using var source = entry.Open();
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaximumZipExpandedSize) return new ArchiveAudit(TooLargeContentMessage, null);
                    expanded.Write(buffer, 0, read);
                }

                var audit = AuditXmlPart(expanded);
                if (audit is not null) return audit;
            }

            return new ArchiveAudit(null, null);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            return new ArchiveAudit(null, UnverifiableWordMessage);
        }
    }

    private static ArchiveAudit? AuditXmlPart(MemoryStream part)
    {
        part.Position = 0;
        try
        {
            using var reader = XmlReader.Create(part, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            while (reader.Read())
            {
                if (reader.Depth > MaximumXmlDepth) return new ArchiveAudit("Dosya yapısı izin verilen iç içe geçme sınırını aşıyor; yüklenmedi.", null);
            }

            return null;
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            return LooksLikeXml(part.GetBuffer().AsSpan(0, (int)part.Length)) ? new ArchiveAudit(null, UnverifiableWordMessage) : null;
        }
    }

    private static bool LooksLikeXml(ReadOnlySpan<byte> content)
    {
        foreach (var value in content)
        {
            if (value is 0xEF or 0xBB or 0xBF or 0xFE or 0xFF or 0x00 or 0x09 or 0x0A or 0x0D or 0x20) continue;
            return value == (byte)'<';
        }

        return false;
    }

    private static void EnsurePdfStreamsAreBounded(byte[] content)
    {
        long total = 0;
        var buffer = new byte[81920];
        var offset = 0;
        while (offset < content.Length)
        {
            var found = content.AsSpan(offset).IndexOf("stream"u8);
            if (found < 0) return;
            var start = offset + found + "stream".Length;
            offset = start;
            while (start < content.Length && content[start] is (byte)'\r' or (byte)'\n') start++;
            if (start >= content.Length || content[start] != 0x78) continue;
            try
            {
                using var source = new ZLibStream(new MemoryStream(content, start, content.Length - start, writable: false), CompressionMode.Decompress);
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaximumPdfExpandedSize) throw new ArgumentException(TooLargeContentMessage);
                }
            }
            catch (InvalidDataException)
            {
            }
        }
    }

    private sealed record ArchiveAudit(string? Violation, string? Unverifiable);
}
