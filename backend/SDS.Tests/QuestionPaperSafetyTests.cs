// T5a-06 tur sonu denetimi: denetlenemeyen ya da denetimi atlatmaya çalışan soru dosyalarının ayrıştırıcıya verilmediğini sınar.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class QuestionPaperSafetyTests
{
    private const string SafetyMessage = "güvenlik denetimi";
    private const string SizeMessage = "izin verilen boyutu";

    [Fact]
    public async Task Y3_3_UnreadableEntryDoesNotSkipChecksAndFileIsNeverParsed()
    {
        var content = WithUnreadableFirstEntry(("word/media/buyuk.bin", new byte[31 * 1024 * 1024]));

        var format = QuestionPaperFileInspector.Inspect(content, "atlatma.docx");
        var result = await ParseAsync(content, format);

        Assert.False(result.Parsed);
        Assert.Empty(result.Questions);
        Assert.Contains(SafetyMessage, result.Error);
    }

    [Fact]
    public async Task Y3_3_UnreadableEntryIsStoredAsUnparseableAndPreviewStaysGuarded()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var user = fixture.Instructor;
        var service = new QuestionPaperService(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));
        using var stream = new MemoryStream(WithUnreadableFirstEntry());

        var upload = (await service.UploadAsync(fixture.ExamId, stream, "atlatma.docx", default))!;
        var preview = (await service.PreviewAsync(fixture.ExamId, upload.Paper.Id, default))!;

        Assert.False(upload.Paper.IsParseable);
        Assert.False(preview.Result.Parsed);
        Assert.Contains(SafetyMessage, preview.Result.Error);
        Assert.Single(await fixture.Context.QuestionPaperVersions.ToListAsync());
    }

    [Theory]
    [InlineData("word/gizli.dat", false)]
    [InlineData("word/gizli", false)]
    [InlineData("word/media/image9.png", false)]
    [InlineData("word/gizli.bin", true)]
    public async Task Y3_3_DeepXmlIsRejectedWhateverThePartExtension(string name, bool utf16)
    {
        var encoding = utf16 ? Encoding.Unicode : Encoding.UTF8;
        var content = WithParts((name, [.. encoding.GetPreamble(), .. encoding.GetBytes(Nested(500))]));

        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(content, "derin.docx"));
        Assert.False((await ParseAsync(content, QuestionPaperFormat.Docx)).Parsed);
    }

    [Fact]
    public void Y3_3_DocumentTypeDeclarationDoesNotHideDeepXml()
    {
        var content = WithParts(("word/gizli.dat", Encoding.UTF8.GetBytes("<!DOCTYPE a>" + Nested(500))));

        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(content, "derin.docx"));
    }

    [Fact]
    public async Task Y3_3_MalformedXmlLookingPartIsNotTreatedAsSafe()
    {
        var content = WithParts(("word/yarim.dat", Encoding.UTF8.GetBytes("<a><b>")));

        var result = await ParseAsync(content, QuestionPaperFileInspector.Inspect(content, "yarim.docx"));

        Assert.False(result.Parsed);
        Assert.Contains(SafetyMessage, result.Error);
    }

    [Fact]
    public async Task Y3_3_BinaryPartsAreNotRejected()
    {
        var binary = Enumerable.Range(0, 4096).Select(index => (byte)(index * 31 + 7)).ToArray();
        var content = WithParts(("word/media/foto.jpg", [0xFF, 0xD8, 0xFF, 0xE0, .. binary]), ("word/media/veri.bin", binary), ("word/media/bos.bin", []));

        var result = await ParseAsync(content, QuestionPaperFileInspector.Inspect(content, "ikili.docx"));

        Assert.True(result.Parsed);
        Assert.Equal(5, result.Questions.Count);
    }

    [Fact]
    public async Task Y3_3_PdfBombWithAlteredStreamHeaderIsNotDecoded()
    {
        var compressed = Compress(101);
        compressed[0] = (byte)'1';
        compressed[1] = (byte)'2';
        var content = Pdf("/FlateDecode", compressed);

        var result = await ParseAsync(content, QuestionPaperFileInspector.Inspect(content, "bomba.pdf"));

        Assert.False(result.Parsed);
        Assert.Contains(SizeMessage, result.Error);
    }

    [Fact]
    public async Task Y3_3_PdfBombBehindAnotherFilterIsNotDecoded()
    {
        var content = Pdf("[/ASCIIHexDecode /FlateDecode]", Encoding.ASCII.GetBytes(Convert.ToHexString(Compress(101)) + ">"));

        var result = await ParseAsync(content, QuestionPaperFileInspector.Inspect(content, "bomba.pdf"));

        Assert.False(result.Parsed);
        Assert.Contains(SizeMessage, result.Error);
    }

    [Fact]
    public async Task Y3_3_PdfFilterThatCannotBeBoundedIsNotDecoded()
    {
        var content = Pdf("/LZWDecode", [0x80, 0x0B, 0x60, 0x50, 0x22, 0x0C, 0x0C, 0x85, 0x01]);

        var result = await ParseAsync(content, QuestionPaperFileInspector.Inspect(content, "lzw.pdf"));

        Assert.False(result.Parsed);
        Assert.Contains(SafetyMessage, result.Error);
    }

    [Fact]
    public async Task Y3_3_HandWrittenFlatePdfStillParses()
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write("BT /F1 12 Tf 50 700 Td (1\\) Soru metni) Tj ET"u8);
        }

        var result = await ParseAsync(Pdf("/FlateDecode", buffer.ToArray()), QuestionPaperFormat.Pdf);

        Assert.True(result.Parsed);
        Assert.Equal("Soru metni", Assert.Single(result.Questions).Text);
    }

    private static Task<QuestionPaperParseResult> ParseAsync(byte[] content, QuestionPaperFormat format) => new QuestionPaperParser().ParseAsync(content, format, default);

    private static string Nested(int depth) => string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));

    private static byte[] WithParts(params (string Name, byte[] Content)[] parts)
    {
        using var buffer = new MemoryStream();
        buffer.Write(QuestionPaperFixtures.Read("soru-kagidi.docx"));
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var target = archive.CreateEntry(name).Open();
                target.Write(content);
            }
        }

        return buffer.ToArray();
    }

    private static byte[] WithUnreadableFirstEntry(params (string Name, byte[] Content)[] following)
    {
        using var buffer = new MemoryStream();
        using (var target = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(target, "customXml/bozuk.bin", [1, 2, 3, 4]);
            foreach (var (name, content) in following) Add(target, name, content);
            using var source = new ZipArchive(new MemoryStream(QuestionPaperFixtures.Read("soru-kagidi.docx")), ZipArchiveMode.Read);
            foreach (var entry in source.Entries)
            {
                using var copy = new MemoryStream();
                using (var original = entry.Open()) original.CopyTo(copy);
                Add(target, entry.FullName, copy.ToArray());
            }
        }

        var bytes = buffer.ToArray();
        var directory = bytes.AsSpan().IndexOf("PK\u0001\u0002"u8);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 99);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(directory + 10), 99);
        return bytes;
    }

    private static void Add(ZipArchive archive, string name, byte[] content)
    {
        using var target = archive.CreateEntry(name).Open();
        target.Write(content);
    }

    private static byte[] Compress(int megabytes)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var block = new byte[1024 * 1024];
            Array.Fill(block, (byte)' ');
            for (var index = 0; index < megabytes; index++) zlib.Write(block);
        }

        return buffer.ToArray();
    }

    private static byte[] Pdf(string filter, byte[] stream)
    {
        using var buffer = new MemoryStream();
        var offsets = new List<long>();
        void Write(string text) => buffer.Write(Encoding.ASCII.GetBytes(text));
        void Object(string body)
        {
            offsets.Add(buffer.Position);
            Write($"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>");
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        offsets.Add(buffer.Position);
        Write($"5 0 obj\n<< /Length {stream.Length} /Filter {filter} >>\nstream\n");
        buffer.Write(stream);
        Write("\nendstream\nendobj\n");
        var table = buffer.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return buffer.ToArray();
    }
}
