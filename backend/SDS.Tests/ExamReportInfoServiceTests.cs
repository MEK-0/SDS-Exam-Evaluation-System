// Sınav tarihi ve değerlendirme metninin yetki, denetim, uzunluk sınırı ve tamamlanmış sınav davranışını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ExamReportInfoServiceTests
{
    [Fact]
    public async Task Y5_27_CompletedExamAcceptsReportInfoWithoutChangingResults()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await ReportTestSupport.PrepareExamAsync(fixture);
        var before = await ResultsAsync(fixture);
        var service = Service(fixture, fixture.Instructor);

        var saved = await service.SaveAsync(fixture.ExamId, new SaveExamReportInfoRequest { ExamDate = new DateOnly(2026, 11, 20), EvaluationNote = "  Konular tekrar edilecek.  " }, default);

        Assert.Equal("Konular tekrar edilecek.", saved!.EvaluationNote);
        fixture.Context.ChangeTracker.Clear();
        Assert.Equal(saved, await service.GetAsync(fixture.ExamId, default));
        Assert.Equal(before, await ResultsAsync(fixture));
        var audit = await fixture.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.ExamReportInfoSaved);
        Assert.Equal(fixture.ExamId, audit.TargetId);
        Assert.Equal(fixture.CourseId, audit.CourseId);
        Assert.Equal(fixture.UserId, audit.ActorUserId);
        Assert.Contains("Konular tekrar edilecek.", audit.NewValue);
    }

    [Fact]
    public async Task Y5_27_UnchangedValuesWriteNoAudit()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Instructor);

        await service.SaveAsync(fixture.ExamId, new SaveExamReportInfoRequest { EvaluationNote = "   " }, default);

        Assert.False(await fixture.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.ExamReportInfoSaved));
    }

    [Fact]
    public async Task Y5_27_NoteLongerThanLimitIsRejected()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var request = new SaveExamReportInfoRequest { EvaluationNote = new string('a', SaveExamReportInfoRequest.MaximumNoteLength + 1) };

        await Assert.ThrowsAsync<ArgumentException>(() => Service(fixture, fixture.Instructor).SaveAsync(fixture.ExamId, request, default));
    }

    [Fact]
    public async Task Y5_27_OutsiderCannotReadOrWriteReportInfo()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var service = Service(fixture, fixture.Outsider);

        Assert.Null(await service.GetAsync(fixture.ExamId, default));
        Assert.Null(await service.SaveAsync(fixture.ExamId, new SaveExamReportInfoRequest { EvaluationNote = "x" }, default));
        Assert.False(await fixture.Context.Exams.AnyAsync(item => item.Id == fixture.ExamId && item.EvaluationNote != null));
    }

    [Theory]
    [InlineData(TermStatus.Closed)]
    [InlineData(TermStatus.Archived)]
    public async Task KK7_Y6_12_ReportInfoIsLockedInClosedTerm(TermStatus status)
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var examId = await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 80m));
        var service = new ExamReportInfoService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Dean), new AuditLog(fixture.Context, fixture.Dean));
        await service.SaveAsync(examId, new SaveExamReportInfoRequest { EvaluationNote = "İlk metin" }, default);
        Assert.False((await service.GetAsync(examId, default))!.IsLocked);
        await fixture.SetTermStatusAsync(fixture.TermId, status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(examId, new SaveExamReportInfoRequest { EvaluationNote = "Sonradan", ExamDate = new DateOnly(2026, 11, 20) }, default));

        var stored = await service.GetAsync(examId, default);
        Assert.Equal("İlk metin", stored!.EvaluationNote);
        Assert.True(stored.IsLocked);
        Assert.Null(stored.ExamDate);
        Assert.Equal(1, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.ExamReportInfoSaved));
    }

    private static ExamReportInfoService Service(ScoringFixture fixture, ICurrentUser user)
    {
        return new ExamReportInfoService(fixture.Context, new AccessPolicy(fixture.Context, user), new AuditLog(fixture.Context, user));
    }

    private static async Task<string> ResultsAsync(ScoringFixture fixture)
    {
        var results = await fixture.Context.ExamResults.AsNoTracking().OrderBy(item => item.ImportedStudentId).ToListAsync();
        return string.Join("|", results.Select(item => $"{item.RawScore};{item.AdjustedScore};{item.FinalizedScore};{item.FinalizedLetterGrade};{item.UpdatedAt:O}"));
    }
}
