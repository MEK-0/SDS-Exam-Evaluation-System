// T5a-06/KK5: soru dosyasının sürümlü saklanmasını, onaydan önce hiçbir şeyin kalıcı olmamasını, erişim ve girdi sınırlarını sınar.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class QuestionPaperServiceTests
{
    [Fact]
    public async Task Y3_3_UploadCreatesNewVersion()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);

        var first = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");
        var second = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.docx");

        Assert.Equal(1, first.Paper.VersionNo);
        Assert.Equal(2, second.Paper.VersionNo);
        var list = (await service.ListAsync(fixture.ExamId, default))!;
        Assert.Equal([2, 1], list.Papers.Select(item => item.VersionNo));
        var download = (await service.DownloadAsync(fixture.ExamId, first.Paper.Id, default))!;
        Assert.Equal(QuestionPaperFixtures.Read("soru-kagidi.pdf"), download.Content);
        Assert.Equal("application/pdf", download.ContentType);
        Assert.Equal("soru-kagidi.pdf", download.FileName);
        Assert.Equal(2, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.QuestionPaperUploaded && item.CourseId == fixture.CourseId));
    }

    [Fact]
    public async Task KK5_Y3_10_NothingSavedBeforeApproval()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);

        var upload = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");
        var preview = (await service.PreviewAsync(fixture.ExamId, upload.Paper.Id, default))!;

        Assert.Equal(7, preview.Result.Questions.Count);
        Assert.Null((await service.ListAsync(fixture.ExamId, default))!.Approval);
        Assert.Empty(await fixture.Context.QuestionPaperApprovals.ToListAsync());
        Assert.Empty(await fixture.Context.ExamAnswerKeys.ToListAsync());
        Assert.Empty(await fixture.Context.ExamQuestions.ToListAsync());
    }

    [Fact]
    public async Task KK5_Y3_10_ApprovalIsRecordedAndDoesNotChangeAnswerKey()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB")));
        var versions = await fixture.Context.ExamAnswerKeyVersions.CountAsync();
        var service = Service(fixture, fixture.Instructor);
        var upload = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");

        await service.ApproveAsync(fixture.ExamId, upload.Paper.Id, Approval((1, "C"), (2, null)), default);

        var approval = (await service.ListAsync(fixture.ExamId, default))!.Approval!;
        Assert.Equal(upload.Paper.Id, approval.QuestionPaperId);
        Assert.Equal(["C", null], approval.Questions.Select(item => item.Answer));
        Assert.Equal(versions, await fixture.Context.ExamAnswerKeyVersions.CountAsync());
        Assert.True(await fixture.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.QuestionPaperApproved));
    }

    [Fact]
    public async Task KK5_Y8_5_CorrectedKeyIsUsedForGrading()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);
        var upload = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");
        Assert.Equal("A", upload.Result.Questions[0].Answer);
        var approval = (await service.ApproveAsync(fixture.ExamId, upload.Paper.Id, Approval((1, "D"), (2, "C")), default))!;
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", string.Concat(approval.Questions.Select(item => item.Answer)))));
        await fixture.AddStudentAsync("100000001", "A", "DC");

        var rows = await fixture.CalculateAsync();

        Assert.Equal(100m, rows["100000001"].RawScore);
    }

    [Fact]
    public async Task KK5_CorruptFileIsStoredAsUnparseableAndCannotBeApproved()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);

        var upload = await UploadAsync(service, fixture.ExamId, Encoding.ASCII.GetBytes("%PDF-1.7\nbozuk içerik"), "bozuk.pdf");

        Assert.False(upload.Paper.IsParseable);
        Assert.Contains("ayrıştırılamadı", upload.Paper.ParseError);
        Assert.Empty(upload.Result.Questions);
        Assert.Single((await service.ListAsync(fixture.ExamId, default))!.Papers);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(fixture.ExamId, upload.Paper.Id, Approval((1, "A")), default));
    }

    [Fact]
    public async Task KK5_EncryptedWordFileIsStoredAsUnparseable()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        byte[] content = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. Encoding.Unicode.GetBytes("EncryptedPackage")];

        var upload = await UploadAsync(Service(fixture, fixture.Instructor), fixture.ExamId, content, "sifreli.docx");

        Assert.False(upload.Paper.IsParseable);
        Assert.Contains("parola korumalı", upload.Paper.ParseError);
    }

    [Theory]
    [InlineData("soru.txt", "%PDF-1.7")]
    [InlineData("soru.pdf", "PK bu bir pdf değil")]
    [InlineData("soru.docx", "%PDF-1.7")]
    [InlineData("soru.docx", "düz metin")]
    [InlineData("soru.pdf", "")]
    public async Task Y3_3_WrongTypeOrSignatureIsRejected(string fileName, string content)
    {
        await using var fixture = await ScoringFixture.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => UploadAsync(Service(fixture, fixture.Instructor), fixture.ExamId, Encoding.UTF8.GetBytes(content), fileName));

        Assert.Empty(await fixture.Context.QuestionPaperVersions.ToListAsync());
    }

    [Fact]
    public async Task Y3_3_FileAboveTenMegabytesIsRejected()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var content = new byte[QuestionPaperFileInspector.MaximumFileSize + 1];
        "%PDF-"u8.CopyTo(content);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => UploadAsync(Service(fixture, fixture.Instructor), fixture.ExamId, content, "buyuk.pdf"));

        Assert.Contains("10 MB", exception.Message);
    }

    [Fact]
    public void Y3_3_ZipBombIsRejected()
    {
        var content = Archive(("word/document.xml", new byte[31 * 1024 * 1024]));

        Assert.True(content.Length < QuestionPaperFileInspector.MaximumFileSize);
        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(content, "bomba.docx"));
    }

    [Fact]
    public void Y3_3_DeeplyNestedWordXmlIsRejected()
    {
        var xml = string.Concat(Enumerable.Repeat("<a>", 500)) + string.Concat(Enumerable.Repeat("</a>", 500));
        var content = Archive(("word/document.xml", Encoding.UTF8.GetBytes(xml)));

        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(content, "derin.docx"));
    }

    [Fact]
    public void Y3_3_OtherZipRenamedToWordIsRejected()
    {
        var content = Archive(("xl/workbook.xml", Encoding.UTF8.GetBytes("<a/>")));

        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(content, "liste.docx"));
    }

    [Fact]
    public void Y3_3_PdfStreamBombIsRejected()
    {
        using var buffer = new MemoryStream();
        buffer.Write("%PDF-1.7\n1 0 obj\n<< /Filter /FlateDecode >>\nstream\n"u8);
        using (var zlib = new ZLibStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var block = new byte[1024 * 1024];
            for (var index = 0; index < 101; index++) zlib.Write(block);
        }

        buffer.Write("\nendstream\nendobj\n"u8);

        Assert.Throws<ArgumentException>(() => QuestionPaperFileInspector.Inspect(buffer.ToArray(), "bomba.pdf"));
    }

    [Fact]
    public async Task Y8_5_FileNameIsStrippedOfPathAndControlCharacters()
    {
        await using var fixture = await ScoringFixture.CreateAsync();

        var upload = await UploadAsync(Service(fixture, fixture.Instructor), fixture.ExamId, QuestionPaperFixtures.Read("soru-kagidi.pdf"), "..\\..\\gizli/\"Ara\r\nSınav\".pdf");

        Assert.Equal("AraSınav.pdf", upload.Paper.FileName);
    }

    [Fact]
    public async Task Y3_3_CompletedExamRejectsUploadAndApprovalButAllowsDownload()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);
        var upload = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.docx"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(fixture.ExamId, upload.Paper.Id, Approval((1, "A")), default));

        Assert.NotNull(await service.DownloadAsync(fixture.ExamId, upload.Paper.Id, default));
        Assert.Single((await service.ListAsync(fixture.ExamId, default))!.Papers);
    }

    [Fact]
    public async Task Y3_3_OutsiderCannotUploadReadDownloadOrApprove()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var paper = (await UploadFixtureAsync(Service(fixture, fixture.Instructor), fixture.ExamId, "soru-kagidi.pdf")).Paper;
        var outsider = Service(fixture, fixture.Outsider);

        Assert.Null(await outsider.UploadAsync(fixture.ExamId, new MemoryStream(), "soru.pdf", default));
        Assert.Null(await outsider.ListAsync(fixture.ExamId, default));
        Assert.Null(await outsider.DownloadAsync(fixture.ExamId, paper.Id, default));
        Assert.Null(await outsider.PreviewAsync(fixture.ExamId, paper.Id, default));
        Assert.Null(await outsider.ApproveAsync(fixture.ExamId, paper.Id, Approval((1, "A")), default));
    }

    [Fact]
    public async Task Y3_3_PaperOfAnotherExamIsNotReachable()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);
        var paper = (await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf")).Paper;
        var versionId = await fixture.Context.Exams.Where(item => item.Id == fixture.ExamId).Select(item => item.OpticalTemplateVersionId).SingleAsync();
        var other = new Exam { Id = Guid.NewGuid(), CourseId = fixture.CourseId, OpticalTemplateVersionId = versionId, ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, CreatedAt = DateTime.UtcNow };
        fixture.Context.Exams.Add(other);
        await fixture.Context.SaveChangesAsync();

        Assert.Null(await service.DownloadAsync(other.Id, paper.Id, default));
        Assert.Null(await service.PreviewAsync(other.Id, paper.Id, default));
        Assert.Null(await service.ApproveAsync(other.Id, paper.Id, Approval((1, "A")), default));
    }

    [Theory]
    [InlineData(1, "F", 10)]
    [InlineData(0, "A", 10)]
    [InlineData(1, "A", -1)]
    public async Task Y3_10_InvalidApprovalIsRejected(int number, string answer, int points)
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);
        var upload = await UploadFixtureAsync(service, fixture.ExamId, "soru-kagidi.pdf");
        var request = new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = number, Answer = answer, Points = points }] };

        await Assert.ThrowsAsync<ArgumentException>(() => service.ApproveAsync(fixture.ExamId, upload.Paper.Id, request, default));

        Assert.Empty(await fixture.Context.QuestionPaperApprovals.ToListAsync());
    }

    private static QuestionPaperService Service(ScoringFixture fixture, ICurrentUser user) => new(fixture.Context, new AccessPolicy(fixture.Context, user), user, new QuestionPaperParser(), new AuditLog(fixture.Context, user));

    private static Task<QuestionPaperPreviewResponse> UploadFixtureAsync(QuestionPaperService service, Guid examId, string name) => UploadAsync(service, examId, QuestionPaperFixtures.Read(name), name);

    private static async Task<QuestionPaperPreviewResponse> UploadAsync(QuestionPaperService service, Guid examId, byte[] content, string fileName)
    {
        using var stream = new MemoryStream(content);
        return (await service.UploadAsync(examId, stream, fileName, default))!;
    }

    private static ApproveQuestionPaperRequest Approval(params (int Number, string? Answer)[] questions)
    {
        return new ApproveQuestionPaperRequest
        {
            Questions = questions.Select(item => new ApprovedQuestionInput { Number = item.Number, Text = "Düzeltilmiş soru", Answer = item.Answer, Points = 50 }).ToList()
        };
    }

    private static byte[] Archive(params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var target = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
                target.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
