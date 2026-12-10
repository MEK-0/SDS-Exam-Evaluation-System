// T6-01: dönem kapanışında onay, eksik veriyle sabitleme, kapalı dönemde düzeltme, yöntem sürümü ve ders taşıma kurallarını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Audit;
using SDS.Application.Courses;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.OpenEnded;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class TermFreezeTests
{
    private const string Reason = "Maddi hata düzeltmesi";
    private const string Student = "111111111";

    [Fact]
    public async Task K43_CloseWithIncompleteCourseNeedsConfirmation()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, (Student, 80m));
        var emptyCourseId = await setup.AddCourseAsync(setup.TermId, "BOS101");
        var completeCourseId = await setup.AddCourseAsync(setup.TermId, "TAM101");
        await setup.CompleteExamAsync(completeCourseId, ExamType.Midterm, (Student, 80m));
        await setup.CompleteExamAsync(completeCourseId, ExamType.Final, (Student, 60m));
        var auditCount = await setup.Context.AuditEntries.CountAsync();

        var preview = await setup.Organization.GetClosePreviewAsync(setup.TermId, default);
        var exception = await Assert.ThrowsAsync<TermCloseConfirmationRequiredException>(() => CloseAsync(setup, false));

        Assert.Equal(["ARS101", "BOS101"], exception.Details.IncompleteCourses.Select(item => item.Code));
        Assert.Equal(preview!.IncompleteCourses.Select(item => item.Code), exception.Details.IncompleteCourses.Select(item => item.Code));
        Assert.Equal([ExamType.Final], exception.Details.IncompleteCourses.First().MissingComponents);
        Assert.Equal([ExamType.Midterm, ExamType.Final], exception.Details.IncompleteCourses.Last().MissingComponents);
        Assert.IsType<TermClosePreviewResponse>(exception.Payload);
        Assert.Equal(TermStatus.Open, (await setup.Context.Terms.AsNoTracking().SingleAsync(item => item.Id == setup.TermId)).Status);
        Assert.Empty(setup.Context.TermResults);
        Assert.Empty(setup.Context.CourseTermFreezes);
        Assert.Equal(auditCount, await setup.Context.AuditEntries.CountAsync());

        await CloseAsync(setup, true);

        Assert.Equal(3, await setup.Context.CourseTermFreezes.CountAsync());
        var audit = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.TermStatusChanged);
        Assert.Contains("ARS101", audit.Reason);
        Assert.Contains("BOS101", audit.Reason);
        Assert.DoesNotContain("TAM101", audit.Reason);
        var incomplete = await setup.TermReport.GetAsync(setup.CourseId, default);
        Assert.True(incomplete!.IsFrozen);
        Assert.Equal("Eksik veri", Assert.Single(incomplete.Students).Status);
        Assert.Equal(80m, incomplete.Students.Single().MidtermScore);
        Assert.Contains("Final", incomplete.FreezeNotice);
        var empty = await setup.TermReport.GetAsync(emptyCourseId, default);
        Assert.True(empty!.IsFrozen);
        Assert.Empty(empty.Students);
        Assert.Empty((await setup.Organization.GetClosePreviewAsync(setup.TermId, default))!.IncompleteCourses);
    }

    [Fact]
    public async Task K43_FrozenIncompleteCourseIgnoresNewRules()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, (Student, 80m));
        await CloseAsync(setup, true);
        var before = await setup.TermReport.GetAsync(setup.CourseId, default);

        await ChangeCurrentRulesAsync(setup, midtermWeight: 100, finalWeight: 0);

        var after = await setup.TermReport.GetAsync(setup.CourseId, default);
        Assert.Equal(before!.Students, after!.Students);
        Assert.Equal(before.Summary, after.Summary);
        Assert.Null(after.Students.Single().WeightedScore);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Archived }, default);
        Assert.Equal(before.Students, (await setup.TermReport.GetAsync(setup.CourseId, default))!.Students);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task H18_CorrectionInClosedTermUpdatesFrozenResult(bool withoutFreezeRecord)
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var policy = await setup.Admin.UpdateGradingPolicyAsync(Policy(), default);
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, (Student, 50m));
        var finalId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, (Student, 50m));
        await CloseAsync(setup, false);
        if (withoutFreezeRecord)
        {
            setup.Context.CourseTermFreezes.RemoveRange(setup.Context.CourseTermFreezes);
            await setup.Context.SaveChangesAsync();
        }
        await ChangeCurrentRulesAsync(setup, midtermWeight: 90, finalWeight: 10);
        var studentId = await StudentIdAsync(setup, finalId);

        await setup.Grades.UpdateAsync(finalId, studentId, new UpdateGradeRequest { AdjustedScore = 100, Reason = Reason }, default);

        var row = await setup.Context.TermResults.AsNoTracking().SingleAsync();
        Assert.Equal(80m, row.WeightedScore);
        Assert.Equal("BB", row.LetterGrade);
        Assert.Equal(40m, row.MidtermWeight);
        Assert.Equal(policy.Id, row.GradingPolicyVersionId);
        Assert.Equal(50m, row.PassThreshold);
        Assert.Equal(1, row.MethodVersion);
        var report = await setup.TermReport.GetAsync(setup.CourseId, default);
        var analysis = await setup.Analysis.GetAsync(finalId, null, default);
        Assert.Equal(analysis!.Students.Single().Score, report!.Students.Single().FinalScore);
        Assert.True(report.IsFrozen);
        Assert.True(await setup.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.TermResultsRecalculated && item.CourseId == setup.CourseId));

        var entry = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradeAdjusted);
        await Audit(setup).UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alındı" }, default);

        Assert.Equal(50m, (await setup.Context.TermResults.AsNoTracking().SingleAsync()).WeightedScore);

        await setup.Grades.AddBonusAsync(finalId, new BonusRequest { ImportedStudentIds = [studentId], Amount = 10, IdempotencyKey = "kapali-bonus", Reason = Reason }, default);

        Assert.Equal(56m, (await setup.Context.TermResults.AsNoTracking().SingleAsync()).WeightedScore);
    }

    [Fact]
    public async Task H18_OpenEndedCorrectionInClosedTermUpdatesFrozenResult()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.AddOpenEndedExamAsync();
        var openEnded = new OpenEndedService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), setup.Grades, new AuditLog(setup.Context, setup.Dean));
        await openEnded.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        var studentId = await StudentIdAsync(setup, examId);
        await openEnded.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 60, Reason = Reason }, default);
        var outcome = await setup.Outcomes.CreateOutcomeAsync(setup.CourseId, new CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default);
        await setup.Outcomes.CompleteExamAsync(examId, new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } }, default);
        await CloseAsync(setup, true);

        await openEnded.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 90, Reason = Reason }, default);

        var row = await setup.Context.TermResults.AsNoTracking().SingleAsync();
        Assert.Equal(90m, row.MidtermScore);
        Assert.Null(row.WeightedScore);
    }

    [Fact]
    public async Task K38_MethodVersionIsStoredWithResults()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var midtermId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, (Student, 50m));
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, (Student, 50m));
        Assert.All(await setup.Context.ExamResults.AsNoTracking().ToListAsync(), item => Assert.Equal(1, item.MethodVersion));
        await CloseAsync(setup, false);

        Assert.Equal(1, (await setup.Context.TermResults.AsNoTracking().SingleAsync()).MethodVersion);
        Assert.Equal(1, (await setup.Context.CourseTermFreezes.AsNoTracking().SingleAsync()).MethodVersion);
        var report = await setup.TermReport.GetAsync(setup.CourseId, default);
        Assert.Equal(1, report!.MethodVersion);
        Assert.Contains("yöntemi sürümü 1", report.FreezeNotice);
        using var workbook = new XLWorkbook(new MemoryStream((await setup.TermReport.ExportAsync(setup.CourseId, default))!));
        Assert.Contains(workbook.Worksheet(1).CellsUsed(), cell => cell.GetString() == report.FreezeNotice);

        var studentId = await StudentIdAsync(setup, midtermId);
        (await setup.Context.ExamResults.SingleAsync(item => item.ExamId == midtermId)).MethodVersion = 2;
        await setup.Context.SaveChangesAsync();
        await Rejected(() => setup.Analysis.GetAsync(midtermId, null, default));
        await Rejected(() => setup.Grades.GetAsync(midtermId, default));
        await Rejected(() => setup.Grades.UpdateAsync(midtermId, studentId, new UpdateGradeRequest { AdjustedScore = 70, Reason = Reason }, default));

        (await setup.Context.TermResults.SingleAsync()).MethodVersion = 2;
        await setup.Context.SaveChangesAsync();
        await Rejected(() => setup.TermReport.GetAsync(setup.CourseId, default));
    }

    [Fact]
    public async Task K43_UnfrozenClosedCourseIsMarkedAsNotFrozen()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, (Student, 50m));
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, (Student, 50m));
        Assert.Null((await setup.TermReport.GetAsync(setup.CourseId, default))!.FreezeNotice);

        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Closed);

        var report = await setup.TermReport.GetAsync(setup.CourseId, default);
        Assert.False(report!.IsFrozen);
        Assert.Null(report.MethodVersion);
        Assert.StartsWith("Sabitlenmemiş", report.FreezeNotice);
    }

    [Fact]
    public async Task K43_ClosePreviewRequiresDeanScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        OrganizationService Service(AccessRole role) => new(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));

        foreach (var role in new[] { AccessRole.Responsible, AccessRole.OwnDepartmentHead, AccessRole.NoRole })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(role).GetClosePreviewAsync(fixture.TermId, default));
        }

        Assert.NotNull(await Service(AccessRole.DeanWithoutStaff).GetClosePreviewAsync(fixture.TermId, default));
        Assert.Null(await Service(AccessRole.DeanWithoutStaff).GetClosePreviewAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Y2_10_TermStatusNeedsDeanScope()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        OrganizationService Service(AccessRole role) => new(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
        var close = new ChangeTermStatusRequest { Status = TermStatus.Closed, ConfirmIncomplete = true };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(AccessRole.ForeignDean).ChangeTermStatusAsync(fixture.TermId, close, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(AccessRole.ForeignDean).GetClosePreviewAsync(fixture.TermId, default));
        Assert.Equal(TermStatus.Open, (await fixture.Context.Terms.AsNoTracking().SingleAsync(item => item.Id == fixture.TermId)).Status);

        var closed = await Service(AccessRole.DeanWithoutStaff).ChangeTermStatusAsync(fixture.TermId, close, default);

        Assert.Equal(TermStatus.Closed, closed!.Status);
    }

    [Fact]
    public async Task Y6_12_CourseCannotMoveIntoOrOutOfClosedTerm()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var courses = new CourseService(setup.Context, setup.Head, new AccessPolicy(setup.Context, setup.Head), new AuditLog(setup.Context, setup.Head));
        var closedTarget = await setup.AddTermAsync("2027-2028", TermSeason.Fall, TermStatus.Closed);
        var archivedTarget = await setup.AddTermAsync("2028-2029", TermSeason.Fall, TermStatus.Archived);
        var openTarget = await setup.AddTermAsync("2029-2030", TermSeason.Fall);
        UpdateCourseRequest Move(Guid academicYearId) => new() { Code = "ARS101", Name = "Taşınan ders", AcademicYearId = academicYearId };

        foreach (var target in new[] { closedTarget, archivedTarget })
        {
            var into = await Assert.ThrowsAsync<InvalidOperationException>(() => courses.UpdateCourseAsync(setup.CourseId, Move(target.AcademicYearId), default));
            Assert.Equal("Ders kapalı ya da arşivlenmiş bir döneme taşınamaz.", into.Message);
        }
        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Closed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => courses.UpdateCourseAsync(setup.CourseId, Move(openTarget.AcademicYearId), default));
        setup.Context.ChangeTracker.Clear();
        Assert.Equal(setup.TermId, (await setup.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == setup.CourseId)).TermId);
        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Open);

        var moved = await courses.UpdateCourseAsync(setup.CourseId, Move(openTarget.AcademicYearId), default);

        Assert.Equal(openTarget.Id, moved!.TermId);
    }

    private static async Task Rejected(Func<Task> call)
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(call);
        Assert.Contains("bilinmeyen bir hesaplama yöntemi", exception.Message);
    }

    private static Task CloseAsync(TermPolicyFixture setup, bool confirm)
    {
        return setup.Organization.ChangeTermStatusAsync(setup.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed, ConfirmIncomplete = confirm }, default);
    }

    private static AuditQueryService Audit(TermPolicyFixture setup)
    {
        return new AuditQueryService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), setup.Grades, new AuditLog(setup.Context, setup.Dean));
    }

    private static Task<Guid> StudentIdAsync(TermPolicyFixture setup, Guid examId)
    {
        return setup.Context.ImportedStudents.AsNoTracking().Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
    }

    private static async Task ChangeCurrentRulesAsync(TermPolicyFixture setup, decimal midtermWeight, decimal finalWeight)
    {
        setup.Context.CourseAssessmentPlanVersions.Add(new CourseAssessmentPlanVersion { Id = Guid.NewGuid(), CourseId = setup.CourseId, VersionNo = 99, MidtermWeight = midtermWeight, FinalWeight = finalWeight, Reason = "Sonradan değişen plan", CreatedAt = DateTime.UtcNow });
        setup.Context.GradingPolicyVersions.Add(new GradingPolicyVersion { Id = Guid.NewGuid(), FacultyId = setup.FacultyId, VersionNo = 99, EffectiveTermId = setup.TermId, AaMinimum = 30, BaMinimum = 25, BbMinimum = 20, CbMinimum = 15, CcMinimum = 10, DcMinimum = 5, MidtermWeight = midtermWeight, FinalWeight = finalWeight, MakeUpWeight = finalWeight, Reason = "Sonradan değişen kural", CreatedAt = DateTime.UtcNow });
        await setup.Context.SaveChangesAsync();
    }

    private static UpdateGradingPolicyRequest Policy()
    {
        return new UpdateGradingPolicyRequest { AaMinimum = 90, BaMinimum = 85, BbMinimum = 80, CbMinimum = 70, CcMinimum = 60, DcMinimum = 50, MidtermWeight = 40, FinalWeight = 60, MakeUpWeight = 60, Reason = "Test gerekçesi" };
    }
}
