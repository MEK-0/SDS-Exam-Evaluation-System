// Y6.16: bonus işleminin tüm öğrencileriyle birlikte yeni ters kayıtlarla ve atomik olarak geri alındığını sınar.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AnswerKeys;
using SDS.Application.Audit;
using SDS.Application.Grades;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BonusUndoTests
{
    private const string Reason = "Soru hatası telafisi";

    [Fact]
    public async Task Y6_16_BonusUndoRevertsEveryStudentWithNewInverseRecords()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await ApplyBonusAsync(host, "bonus-1", students.StudentOne, students.StudentThree);
        var originals = await host.Context.GradeAdjustments.AsNoTracking().ToListAsync();
        var entry = await BonusEntryAsync(host);
        host.As(AccessRole.DeanWithoutStaff);
        var query = host.Service<IAuditQueryService>();
        Assert.True((await query.GetAsync(new AuditEntryQuery { Action = AuditActions.BonusApplied }, default)).Items.Single().CanUndo);

        var undone = await query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Bonus yanlış verildi" }, default);

        Assert.Equal(AuditActions.UndoGradeBonus, undone!.Action);
        Assert.Equal(entry.Id, undone.ReversesEntryId);
        Assert.Equal(100m, await ScoreAsync(host, students.StudentOne));
        Assert.Equal(0m, await ScoreAsync(host, students.StudentThree));
        var adjustments = await host.Context.GradeAdjustments.AsNoTracking().ToListAsync();
        Assert.Equal(4, adjustments.Count);
        foreach (var original in originals)
        {
            var kept = adjustments.Single(item => item.Id == original.Id);
            Assert.Equal(original.NewScore, kept.NewScore);
            Assert.Equal(original.Amount, kept.Amount);
            var inverse = adjustments.Single(item => item.ExamResultId == original.ExamResultId && item.Id != original.Id);
            Assert.Equal(-original.Amount, inverse.Amount);
            Assert.Equal("Bonus yanlış verildi", inverse.Reason);
        }
        var listed = await query.GetAsync(new AuditEntryQuery { Action = AuditActions.BonusApplied }, default);
        Assert.False(listed.Items.Single().CanUndo);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Tekrar" }, default));
        Assert.Equal("Bu işlem daha önce geri alınmış.", error.Message);

        host.As(AccessRole.DeanWhoIsStaff);
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AA")), default);
        await host.Service<IGradeService>().CalculateAsync(host.Fixture.ExamId, default);
        Assert.Equal(50m, await ScoreAsync(host, students.StudentOne));
        Assert.Equal(50m, await ScoreAsync(host, students.StudentThree));
    }

    [Fact]
    public async Task Y6_16_BonusUndoAfterRecalculationRemovesOnlyTheBonus()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await ApplyBonusAsync(host, "bonus-1", students.StudentThree);
        var entry = await BonusEntryAsync(host);
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AA")), default);
        await host.Service<IGradeService>().CalculateAsync(host.Fixture.ExamId, default);
        Assert.Equal(55m, await ScoreAsync(host, students.StudentThree));
        host.As(AccessRole.DeanWithoutStaff);

        await host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alındı" }, default);

        Assert.Equal(50m, await ScoreAsync(host, students.StudentThree));
    }

    [Fact]
    public async Task Y6_16_BonusUndoWithLaterAdjustmentReturns409AndChangesNothing()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await ApplyBonusAsync(host, "bonus-1", students.StudentOne, students.StudentThree);
        var entry = await BonusEntryAsync(host);
        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentThree, new UpdateGradeRequest { AdjustedScore = 30, Reason = Reason }, default);
        host.As(AccessRole.DeanWithoutStaff);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alma" }, default));

        Assert.Equal(100m, await ScoreAsync(host, students.StudentOne));
        Assert.Equal(30m, await ScoreAsync(host, students.StudentThree));
        Assert.Equal(3, await host.Context.GradeAdjustments.CountAsync());
        Assert.Equal(0, await host.Context.AuditEntries.CountAsync(item => item.ReversesEntryId != null));
    }

    [Fact]
    public async Task Y6_16_BonusUndoRequiresManagementAccessAndReason()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await ApplyBonusAsync(host, "bonus-1", students.StudentThree);
        var entry = await BonusEntryAsync(host);
        var query = host.Service<IAuditQueryService>();

        foreach (var role in new[] { AccessRole.OtherDepartmentHead, AccessRole.ForeignDean })
        {
            host.As(role);
            Assert.Null(await query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Yetkisiz" }, default));
        }
        foreach (var role in new[] { AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.NoRole })
        {
            host.As(role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Yetkisiz" }, default));
        }
        host.As(AccessRole.DeanWithoutStaff);
        await Assert.ThrowsAsync<ArgumentException>(() => query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = " " }, default));

        Assert.Equal(5m, await ScoreAsync(host, students.StudentThree));
    }

    [Fact]
    public async Task Y6_16_BonusUndoOnCompletedExamUpdatesFinalizedResultAndTermFreeze()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.CompleteExamAsync(setup.CourseId, ExamType.Midterm, ("100000001", 75m));
        var studentId = await setup.Context.ImportedStudents.AsNoTracking().Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
        await setup.Grades.AddBonusAsync(examId, new BonusRequest { ImportedStudentIds = [studentId], Amount = 20, IdempotencyKey = "kesin-bonus", Reason = Reason }, default);
        var entry = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.BonusApplied);
        await setup.CompleteExamAsync(setup.CourseId, ExamType.Final, ("100000001", 60m));
        var access = new AccessPolicy(setup.Context, setup.Dean);
        var query = new AuditQueryService(setup.Context, setup.Dean, access, setup.Grades, new AuditLog(setup.Context, setup.Dean));

        await query.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alındı" }, default);

        var result = await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == studentId);
        Assert.Equal(75m, result.AdjustedScore);
        Assert.Equal(75m, result.FinalizedScore);
        await setup.Organization.ChangeTermStatusAsync(setup.TermId, new SDS.Application.Organization.ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        Assert.Equal(75m, (await setup.Context.TermResults.AsNoTracking().SingleAsync()).MidtermScore);
    }

    [Fact]
    public async Task Y6_16_BonusUndoAfterOpenEndedRegradeReturns409()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var examId = await host.AddOpenEndedExamAsync(true);
        var open = host.Service<IOpenEndedService>();
        await open.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 80, Reason = Reason }, default);
        await host.Service<IGradeService>().AddBonusAsync(examId, new BonusRequest { ImportedStudentIds = [studentId], Amount = 5, IdempotencyKey = "acik-bonus", Reason = Reason }, default);
        var entry = await BonusEntryAsync(host);
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 90, Reason = Reason }, default);
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 85, Reason = Reason }, default);
        host.As(AccessRole.DeanWithoutStaff);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alma" }, default));

        Assert.Equal(85m, await ScoreAsync(host, studentId));
    }

    private static async Task ApplyBonusAsync(AuditScenarioHost host, string key, params Guid[] studentIds)
    {
        await host.Service<IGradeService>().AddBonusAsync(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [.. studentIds], Amount = 5, IdempotencyKey = key, Reason = Reason }, default);
    }

    private static async Task<AuditEntry> BonusEntryAsync(AuditScenarioHost host)
    {
        return await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.BonusApplied);
    }

    private static async Task<decimal?> ScoreAsync(AuditScenarioHost host, Guid studentId)
    {
        return (await host.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == studentId)).AdjustedScore;
    }
}
