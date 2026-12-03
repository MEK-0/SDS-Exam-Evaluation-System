// T2-03: denetim kaydının kapsamını (fakülte/ders), gerekçe zorunluluğunu, kişisel veri içermemesini ve giriş kayıtlarını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Auth;
using SDS.Application.Grades;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class AuditTrailTests
{
    private const string Reason = "Optik okuma hatası düzeltildi";

    [Fact]
    public async Task Y3_22_GradeAdjustmentRequiresReason()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var grades = host.Service<IGradeService>();
        var adjustmentCount = await host.Context.GradeAdjustments.CountAsync();

        var empty = await Assert.ThrowsAsync<ArgumentException>(() => grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = "   " }, default));
        var bonus = await Assert.ThrowsAsync<ArgumentException>(() => grades.AddBonusAsync(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [students.StudentOne], Amount = 5, IdempotencyKey = "anahtar", Reason = "" }, default));

        Assert.Equal("Not değişikliği için gerekçe girilmelidir.", empty.Message);
        Assert.Equal("Not değişikliği için gerekçe girilmelidir.", bonus.Message);
        Assert.Equal(adjustmentCount, await host.Context.GradeAdjustments.CountAsync());
    }

    [Fact]
    public async Task Y3_22_GradeAdjustmentStoresReasonAndWritesAuditEntryWithScope()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();

        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = $"  {Reason}  " }, default);

        var adjustment = await host.Context.GradeAdjustments.SingleAsync();
        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.GradeAdjusted);
        Assert.Equal(Reason, adjustment.Reason);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal(adjustment.Id, entry.TargetId);
        Assert.Equal("100", entry.OldValue);
        Assert.Equal("40", entry.NewValue);
        Assert.Equal(host.Fixture.CourseId, entry.CourseId);
        Assert.Equal(host.Fixture.OwnFacultyId, entry.FacultyId);
        Assert.Equal(host.Fixture.UserId(AccessRole.DeanWhoIsStaff), entry.ActorUserId);
    }

    [Fact]
    public async Task Y3_22_BonusStoresReasonOnEveryAdjustmentAndWritesAuditEntry()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();

        await host.Service<IGradeService>().AddBonusAsync(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [students.StudentOne, students.StudentTwo], Amount = 3, IdempotencyKey = "bonus-1", Reason = Reason }, default);

        Assert.All(await host.Context.GradeAdjustments.ToListAsync(), item => Assert.Equal(Reason, item.Reason));
        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.BonusApplied);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal("Amount=3;Students=2", entry.NewValue);
    }

    [Fact]
    public async Task Y2_21_OpenEndedGradeRequiresReasonAndAudits()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var examId = await host.AddOpenEndedExamAsync(true);
        var open = host.Service<IOpenEndedService>();
        await open.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default);
        var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 80, Reason = " " }, default));
        Assert.Equal(0, await host.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.OpenEndedGradeSaved));
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 80, Reason = Reason }, default);
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 90, Reason = "Yeniden okuma" }, default);

        var entries = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.OpenEndedGradeSaved).OrderBy(item => item.CreatedAt).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Null(entries[0].OldValue);
        Assert.Equal("80", entries[0].NewValue);
        Assert.Equal("80", entries[1].OldValue);
        Assert.Equal("90", entries[1].NewValue);
        Assert.Equal(host.Fixture.CourseId, entries[1].CourseId);
        Assert.Equal("Yeniden okuma", entries[1].Reason);
    }

    [Fact]
    public async Task Y3_22_UnchangedGradeWritesNoAdjustmentOrAuditEntry()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var audits = await host.Context.AuditEntries.CountAsync();

        var response = await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 100, Reason = Reason }, default);

        Assert.False(response!.Rows.Single(item => item.ImportedStudentId == students.StudentOne).IsManuallyAdjusted);
        Assert.Equal(0, await host.Context.GradeAdjustments.CountAsync());
        Assert.Equal(audits, await host.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task Y2_21_UnchangedDraftOpenEndedGradeWritesNoAuditEntry()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var examId = await host.AddOpenEndedExamAsync(true);
        var open = host.Service<IOpenEndedService>();
        await open.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default);
        var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 80, Reason = Reason }, default);
        await host.Service<IGradeService>().AddBonusAsync(examId, new BonusRequest { ImportedStudentIds = [studentId], Amount = 5, IdempotencyKey = "taslak-bonus", Reason = Reason }, default);

        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = 85, Reason = Reason }, default);
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { IsAbsent = true, Reason = Reason }, default);
        await open.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { IsAbsent = true, Reason = Reason }, default);

        Assert.Equal(2, await host.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.OpenEndedGradeSaved));
    }

    [Fact]
    public async Task Y6_5_AuditEntryContainsNoStudentPersonalData()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var grades = host.Service<IGradeService>();
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        await grades.AddBonusAsync(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [students.StudentTwo], Amount = 2, IdempotencyKey = "b", Reason = Reason }, default);
        await grades.CalculateAsync(host.Fixture.ExamId, default);
        var open = await host.AddOpenEndedExamAsync(true);
        await host.Service<IOpenEndedService>().SaveSettingsAsync(open, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        var openStudent = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == open).Select(item => item.Id).SingleAsync();
        await host.Service<IOpenEndedService>().SaveGradeAsync(open, openStudent, new OpenEndedGradeRequest { RawScore = 50, Reason = Reason }, default);

        var entries = await host.Context.AuditEntries.AsNoTracking().ToListAsync();
        var personal = (await host.Context.ImportedStudents.AsNoTracking().ToListAsync())
            .SelectMany(item => new[] { item.StudentNumber, item.FirstName, item.LastName })
            .Distinct()
            .ToList();

        Assert.NotEmpty(entries);
        foreach (var entry in entries)
        {
            var text = string.Join('|', entry.Action, entry.TargetType, entry.OldValue, entry.NewValue, entry.Reason);
            var tokens = System.Text.RegularExpressions.Regex.Split(text, @"[^\p{L}\p{N}]+").ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(personal, value => tokens.Contains(value));
        }
    }

    [Fact]
    public async Task Y6_5_LoginFailureDoesNotStoreUsername()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.AsAnonymous();
        var auth = host.Service<IAuthService>();
        const string unknown = "bilinmeyen.kisi@sds.local";
        var knownUserId = await host.AddUserWithPasswordAsync("Dogru.Parola1");
        var knownUsername = (await host.Context.Users.SingleAsync(item => item.Id == knownUserId)).Username;

        Assert.Null(await auth.LoginAsync(new LoginRequest { Username = unknown, Password = "yanlis" }, default));
        Assert.Null(await auth.LoginAsync(new LoginRequest { Username = knownUsername, Password = "yanlis" }, default));

        var entries = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.LoginFailed).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, item => item.ActorUserId == null && item.TargetId == null);
        Assert.Contains(entries, item => item.ActorUserId == knownUserId);
        foreach (var entry in entries)
        {
            var text = string.Join('|', entry.Action, entry.TargetType, entry.OldValue, entry.NewValue, entry.Reason);
            Assert.DoesNotContain(unknown, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(knownUsername, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Y6_5_LoginSuccessWritesAuditEntryWithUserIdOnly()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.AsAnonymous();
        var userId = await host.AddUserWithPasswordAsync("Dogru.Parola1");
        var username = (await host.Context.Users.SingleAsync(item => item.Id == userId)).Username;

        var response = await host.Service<IAuthService>().LoginAsync(new LoginRequest { Username = username, Password = "Dogru.Parola1" }, default);

        Assert.NotNull(response);
        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.LoginSucceeded);
        Assert.Equal(userId, entry.ActorUserId);
        Assert.Equal(userId, entry.TargetId);
        Assert.DoesNotContain(username, string.Join('|', entry.OldValue, entry.NewValue, entry.Reason), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Y6_5_PasswordChangeWritesAuditEntryWithoutPasswords()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var userId = await host.AddUserWithPasswordAsync("Eski.Parola1");

        Assert.True(await host.Service<IAuthService>().ChangePasswordAsync(userId, new ChangePasswordRequest { CurrentPassword = "Eski.Parola1", NewPassword = "Yeni.Parola2" }, default));
        Assert.False(await host.Service<IAuthService>().ChangePasswordAsync(userId, new ChangePasswordRequest { CurrentPassword = "yanlis", NewPassword = "Baska.Parola3" }, default));

        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.PasswordChanged);
        Assert.Equal(userId, entry.ActorUserId);
        Assert.Null(entry.OldValue);
        Assert.Null(entry.NewValue);
    }

    [Fact]
    public async Task Y6_5_ExistingAndNewEntriesResolveFacultyAndCourseFromTarget()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(AccessRole.DeanWhoIsStaff);
        var log = host.Service<IAuditLog>();

        await log.WriteAsync("Test", "Course", host.Fixture.OtherCourseId, null, null, null, default);
        await log.WriteAsync("Test", "Exam", host.Fixture.ExamId, null, null, null, default);
        await log.WriteAsync("Test", "Faculty", host.Fixture.ForeignFacultyId, null, null, null, default);
        await log.WriteAsync("Test", "Department", host.Fixture.ForeignDepartmentId, null, null, null, default);
        await log.WriteAsync("Test", "Term", host.Fixture.TermId, null, null, null, default);
        await host.Context.SaveChangesAsync();

        var entries = await host.Context.AuditEntries.ToListAsync();
        var course = entries.Single(item => item.TargetType == "Course");
        Assert.Equal(host.Fixture.OtherCourseId, course.CourseId);
        Assert.Equal(host.Fixture.OwnFacultyId, course.FacultyId);
        var exam = entries.Single(item => item.TargetType == "Exam");
        Assert.Equal(host.Fixture.CourseId, exam.CourseId);
        Assert.Equal(host.Fixture.ForeignFacultyId, entries.Single(item => item.TargetType == "Faculty").FacultyId);
        Assert.Equal(host.Fixture.ForeignFacultyId, entries.Single(item => item.TargetType == "Department").FacultyId);
        var term = entries.Single(item => item.TargetType == "Term");
        Assert.Null(term.FacultyId);
        Assert.Null(term.CourseId);
    }

    [Fact]
    public async Task Y6_5_AuditEntryWriteJoinsCallerTransaction()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var before = await host.Context.AuditEntries.CountAsync();
        var grades = host.Service<IGradeService>();

        await Assert.ThrowsAsync<ArgumentException>(() => grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = "" }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 140, Reason = Reason }, default));

        Assert.Equal(before, await host.Context.AuditEntries.CountAsync());
    }
}
