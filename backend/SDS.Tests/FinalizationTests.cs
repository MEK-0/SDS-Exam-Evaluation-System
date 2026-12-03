// T2-06/KK7: sınav tamamlanınca sonuçların sabitlenmesini, dönem kapanınca dönem sonuçlarının sabitlenmesini ve arşiv korumasını uçtan uca sınar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class FinalizationTests
{
    [Fact]
    public async Task KK7_Y2_30_CompletedExamResultsUnchangedByNewPolicyVersion()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var first = await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50), default);
        var examId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("100000001", 100m), ("100000002", 75m));

        var frozen = await setup.Context.ExamResults.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync();
        Assert.All(frozen, row =>
        {
            Assert.NotNull(row.FinalizedAt);
            Assert.Equal(first.Id, row.GradingPolicyVersionId);
            Assert.NotNull(row.AnswerKeyVersionId);
        });
        Assert.Equal(new[] { 75m, 100m }, frozen.Select(item => item.FinalizedScore!.Value).OrderBy(item => item).ToArray());
        var before = await setup.Grades.GetAsync(examId, default);
        var analysisBefore = await setup.Analysis.GetAsync(examId, null, default);

        var second = await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 70, ba: 60, bb: 50, cb: 40, cc: 30, dc: 20), default);

        Assert.Equal(second.Id, (await setup.Reader.GetForCourseAsync(setup.CourseId, default)).VersionId);
        var after = await setup.Grades.GetAsync(examId, default);
        Assert.Equal(before!.Rows.Select(item => (item.StudentNumber, item.LetterGrade, item.AdjustedScore)), after!.Rows.Select(item => (item.StudentNumber, item.LetterGrade, item.AdjustedScore)));
        Assert.Equal("CB", after.Rows.Single(item => item.StudentNumber == "100000002").LetterGrade);
        Assert.True(after.IsFinalized);
        var analysisAfter = await setup.Analysis.GetAsync(examId, null, default);
        Assert.Equal(analysisBefore!.Summary.Average, analysisAfter!.Summary.Average);
        Assert.Equal(analysisBefore.Students.Select(item => item.Score), analysisAfter.Students.Select(item => item.Score));
    }

    [Fact]
    public async Task KK7_Y2_30_CompletedExamRecalculationReturns409()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("100000001", 100m));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Grades.CalculateAsync(examId, default));

        Assert.Contains("yeniden hesaplanamaz", exception.Message);
        Assert.Equal(100m, (await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ExamId == examId)).FinalizedScore);
    }

    [Fact]
    public async Task KK7_Y8_7_AdjustmentAfterFinalizeUpdatesStatsAndAudits()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50), default);
        var examId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("100000001", 100m), ("100000002", 75m));
        var student = await setup.Context.ImportedStudents.AsNoTracking().SingleAsync(item => item.StudentNumber == "100000002");
        var analysisBefore = await setup.Analysis.GetAsync(examId, null, default);
        Assert.Equal(87.5m, analysisBefore!.Summary.Average);

        await Assert.ThrowsAsync<ArgumentException>(() => setup.Grades.UpdateAsync(examId, student.Id, new UpdateGradeRequest { AdjustedScore = 90, Reason = " " }, default));
        var updated = await setup.Grades.UpdateAsync(examId, student.Id, new UpdateGradeRequest { AdjustedScore = 90, Reason = "Maddi hata düzeltmesi" }, default);

        var row = updated!.Rows.Single(item => item.StudentNumber == "100000002");
        Assert.Equal(90m, row.AdjustedScore);
        Assert.Equal("BA", row.LetterGrade);
        Assert.Equal(95m, updated.Summary.AverageScore);
        var stored = await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == student.Id);
        Assert.Equal(90m, stored.FinalizedScore);
        Assert.Equal("BA", stored.FinalizedLetterGrade);
        Assert.NotNull(stored.FinalizedAt);
        Assert.Equal(95m, (await setup.Analysis.GetAsync(examId, null, default))!.Summary.Average);
        var audit = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradeAdjusted);
        Assert.Equal("75", audit.OldValue);
        Assert.Equal("90", audit.NewValue);
        Assert.Equal("Maddi hata düzeltmesi", audit.Reason);
    }

    [Fact]
    public async Task KK7_Y6_9_FinalizedExamAnswerKeyVersionIsFixed()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("100000001", 100m));
        var versionId = await setup.Context.ExamAnswerKeyVersions.AsNoTracking().Where(item => item.ExamId == examId).Select(item => item.Id).SingleAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.AnswerKeys.UpdateAsync(examId, ScoringFixture.KeyRequest(100, 2, ("A", "AA")), default));

        Assert.Contains("değiştirilemez", exception.Message);
        Assert.Equal(1, await setup.Context.ExamAnswerKeyVersions.CountAsync(item => item.ExamId == examId));
        Assert.Equal(versionId, (await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ExamId == examId)).AnswerKeyVersionId);
    }

    [Fact]
    public async Task KK7_Y2_30_CompletedExamWithoutFrozenValuesFallsBackToCalculatedScores()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50), default);
        await setup.AddCompletedExamAsync(ExamType.Midterm, 90m);
        await setup.AddCompletedExamAsync(ExamType.Final, 90m);

        var student = (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students.Single();

        Assert.Equal(90m, student.WeightedScore);
        Assert.Equal("BA", student.LetterGrade);
    }

    [Fact]
    public async Task KK7_Y6_12_TermCloseFreezesTermResults()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var policy = await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50), default);
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("111111111", 90m));
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, ("111111111", 90m));
        var live = await setup.TermReport.GetAsync(setup.CourseId, default);

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);

        var frozen = await setup.Context.TermResults.AsNoTracking().SingleAsync();
        Assert.Equal(policy.Id, frozen.GradingPolicyVersionId);
        Assert.Equal(90m, frozen.WeightedScore);
        Assert.Equal("BA", frozen.LetterGrade);
        Assert.Equal(setup.CourseId, frozen.CourseId);
        var fromFrozen = await setup.TermReportWith(new ThrowingPolicyReader()).GetAsync(setup.CourseId, default);
        Assert.Equal(live!.Students, fromFrozen!.Students);
        Assert.Equal(live.Summary, fromFrozen.Summary);
        Assert.NotNull(await setup.TermReportWith(new ThrowingPolicyReader()).ExportAsync(setup.CourseId, default));

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Archived }, default);
        Assert.Equal(1, await setup.Context.TermResults.CountAsync());
        Assert.Equal(live.Students, (await setup.TermReportWith(new ThrowingPolicyReader()).GetAsync(setup.CourseId, default))!.Students);
    }

    [Fact]
    public async Task KK7_Y6_12_ReopenedTermReleasesFrozenResults()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50), default);
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("111111111", 90m));
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, ("111111111", 90m));
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        Assert.Equal(1, await setup.Context.TermResults.CountAsync());

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Open }, default);

        Assert.Empty(setup.Context.TermResults);
        var entry = await setup.Context.AuditEntries.AsNoTracking().OrderBy(item => item.CreatedAt).LastAsync(item => item.Action == AuditActions.TermStatusChanged);
        Assert.Contains("kaldırıldı", entry.Reason);
    }

    [Fact]
    public async Task KK7_E2E_CorrectionReflectsThenArchivedTermKeepsOldRules()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, ba: 80, bb: 70, cb: 60, cc: 50, dc: 40), default);
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("111111111", 80m));
        var finalId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, ("111111111", 90m));
        Assert.Equal(("BA", 86m), Row(await setup.TermReport.GetAsync(setup.CourseId, default)));

        var student = await setup.Context.ImportedStudents.AsNoTracking().SingleAsync(item => item.ExamImport.ExamId == finalId);
        await setup.Grades.UpdateAsync(finalId, student.Id, new UpdateGradeRequest { AdjustedScore = 100, Reason = "Cevap anahtarı hatası düzeltildi" }, default);
        Assert.Equal(("AA", 92m), Row(await setup.TermReport.GetAsync(setup.CourseId, default)));

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Archived }, default);
        var nextTerm = await setup.AddTermAsync("2027-2028", TermSeason.Fall);
        var archivedRequest = Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50);
        archivedRequest.EffectiveTermId = setup.TermId;
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Admin.UpdateGradingPolicyAsync(archivedRequest, default));
        var nextRequest = Policy(aa: 95, ba: 85, bb: 80, cb: 70, cc: 60, dc: 50);
        nextRequest.EffectiveTermId = nextTerm.Id;
        nextRequest.MidtermWeight = 50;
        nextRequest.FinalWeight = 50;
        nextRequest.MakeUpWeight = 50;
        await setup.Admin.UpdateGradingPolicyAsync(nextRequest, default);

        var oldReport = await setup.TermReportWith(new ThrowingPolicyReader()).GetAsync(setup.CourseId, default);
        Assert.Equal(("AA", 92m), Row(oldReport));
        Assert.Equal(40m, oldReport!.Summary.MidtermWeight);
        Assert.Equal(60m, oldReport.Summary.FinalWeight);

        var newCourseId = await setup.AddCourseAsync(nextTerm.Id, "YENI201");
        await setup.CompleteExamAsync(newCourseId, ExamType.Midterm, ("222222222", 80m));
        await setup.CompleteExamAsync(newCourseId, ExamType.Final, ("222222222", 100m));
        var newReport = await setup.TermReport.GetAsync(newCourseId, default);
        Assert.Equal(("BA", 90m), Row(newReport));
        Assert.Equal(50m, newReport!.Summary.MidtermWeight);
    }

    [Fact]
    public async Task KK7_Y2_30_CompletedOpenEndedExamIsFrozenAndOnlyReasonedGradeEditsApply()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.Admin.UpdateGradingPolicyAsync(Policy(aa: 90, ba: 80, bb: 70, cb: 60, cc: 50, dc: 40), default);
        var examId = await setup.AddOpenEndedExamAsync();
        var access = new SDS.Infrastructure.Services.AccessPolicy(setup.Context, setup.Dean);
        var audit = new SDS.Infrastructure.Services.AuditLog(setup.Context, setup.Dean);
        var openEnded = new SDS.Infrastructure.Services.OpenEndedService(setup.Context, setup.Dean, access, setup.Grades, audit);
        await openEnded.SaveSettingsAsync(examId, new SDS.Application.OpenEnded.SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        var openEndedKey = await setup.Context.ExamAnswerKeys.SingleAsync(item => item.ExamId == examId);
        setup.Context.ExamBooklets.Add(new ExamBooklet { Id = Guid.NewGuid(), ExamAnswerKeyId = openEndedKey.Id, BookletCode = "A", QuestionCount = 2 });
        await setup.Context.SaveChangesAsync();
        var student = await setup.Context.ImportedStudents.AsNoTracking().SingleAsync(item => item.ExamImport.ExamId == examId);
        await openEnded.SaveGradeAsync(examId, student.Id, new SDS.Application.OpenEnded.OpenEndedGradeRequest { RawScore = 85, Reason = "İlk giriş" }, default);
        var outcome = await setup.Outcomes.CreateOutcomeAsync(setup.CourseId, new SDS.Application.LearningOutcomes.CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default);
        var request = new SDS.Application.LearningOutcomes.CompleteExamRequest { LearningOutcomeMappings = new SDS.Application.LearningOutcomes.SaveLearningOutcomeMappingsRequest { Mappings = [new SDS.Application.LearningOutcomes.LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } };
        await setup.Outcomes.CompleteExamAsync(examId, request, default);

        var frozen = await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ExamId == examId);
        Assert.Equal(85m, frozen.FinalizedScore);
        Assert.Equal("BA", frozen.FinalizedLetterGrade);
        await Assert.ThrowsAsync<InvalidOperationException>(() => openEnded.SaveSettingsAsync(examId, new SDS.Application.OpenEnded.SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => openEnded.ImportGradesAsync(examId, new MemoryStream(), "notlar.xlsx", default));

        await openEnded.SaveGradeAsync(examId, student.Id, new SDS.Application.OpenEnded.OpenEndedGradeRequest { RawScore = 95, Reason = "Okuma hatası düzeltmesi" }, default);

        var corrected = await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ExamId == examId);
        Assert.Equal(95m, corrected.FinalizedScore);
        Assert.Equal("AA", corrected.FinalizedLetterGrade);
    }

    [Fact]
    public async Task KK7_Y6_12_TermReportIsFrozenOnlyWhenReadFromStoredResults()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("111111111", 90m));
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, ("111111111", 90m));
        Assert.False((await setup.TermReport.GetAsync(setup.CourseId, default))!.IsFrozen);

        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Closed);
        Assert.False((await setup.TermReport.GetAsync(setup.CourseId, default))!.IsFrozen);

        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Open);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        Assert.True((await setup.TermReport.GetAsync(setup.CourseId, default))!.IsFrozen);

        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Open }, default);
        Assert.False((await setup.TermReport.GetAsync(setup.CourseId, default))!.IsFrozen);
    }

    private static (string? Letter, decimal? Weighted) Row(SDS.Application.TermAnalysis.TermAnalysisResponse? report)
    {
        var student = report!.Students.Single();
        return (student.LetterGrade, student.WeightedScore);
    }

    private static UpdateGradingPolicyRequest Policy(decimal aa, decimal ba, decimal bb, decimal cb, decimal cc, decimal dc)
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = aa,
            BaMinimum = ba,
            BbMinimum = bb,
            CbMinimum = cb,
            CcMinimum = cc,
            DcMinimum = dc,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = "Test gerekçesi"
        };
    }

    private sealed class ThrowingPolicyReader : IGradingPolicyReader
    {
        public Task<GradingPolicySnapshot> GetForTermAsync(Guid facultyId, Guid termId, CancellationToken cancellationToken) => throw new InvalidOperationException("Sabitlenmiş dönem raporu güncel not kuralını okumamalı.");

        public Task<GradingPolicySnapshot> GetForCourseAsync(Guid courseId, CancellationToken cancellationToken) => throw new InvalidOperationException("Sabitlenmiş dönem raporu güncel not kuralını okumamalı.");

        public Task<IReadOnlyCollection<GradingPolicySnapshot>> GetVersionsAsync(Guid facultyId, CancellationToken cancellationToken) => throw new InvalidOperationException("Sabitlenmiş dönem raporu güncel not kuralını okumamalı.");

        public Task<GradingPolicySnapshot?> GetByIdAsync(Guid versionId, CancellationToken cancellationToken) => throw new InvalidOperationException("Sabitlenmiş dönem raporu güncel not kuralını okumamalı.");
    }
}
