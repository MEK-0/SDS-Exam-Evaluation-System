// T2-04: denetim kaydı listesinin kapsamını, salt okunurluğunu ve üç işlemin geri alınmasını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.AnswerKeys;
using SDS.Application.Audit;
using SDS.Application.Grades;
using SDS.Application.Matching;
using SDS.Domain.Entities;
using SDS.Application.Security;
using Xunit;

namespace SDS.Tests;

public sealed class AuditQueryTests
{
    private const string Reason = "Optik okuma hatası düzeltildi";

    [Fact]
    public async Task Y2_9_DeanSeesOnlyOwnFacultyAudit()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var ids = await SeedEntriesAsync(host);

        host.As(AccessRole.DeanWithoutStaff);
        var own = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);
        host.As(AccessRole.ForeignDean);
        var foreign = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);

        Assert.Equal([ids.OwnFaculty, ids.OwnCourse, ids.OtherDepartmentCourse], own.Items.Select(item => item.Id).OrderBy(item => item == ids.OwnFaculty ? 0 : item == ids.OwnCourse ? 1 : 2));
        Assert.DoesNotContain(own.Items, item => item.Id == ids.ForeignFaculty || item.Id == ids.System);
        Assert.Equal([ids.ForeignFaculty], foreign.Items.Select(item => item.Id));
        Assert.Equal(1, foreign.TotalCount);
    }

    [Fact]
    public async Task Y2_9_DepartmentHeadSeesOnlyOwnDepartment()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var ids = await SeedEntriesAsync(host);

        host.As(AccessRole.OwnDepartmentHead);
        var own = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);
        host.As(AccessRole.OtherDepartmentHead);
        var other = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);

        Assert.Equal([ids.OwnCourse], own.Items.Select(item => item.Id));
        Assert.Equal([ids.OtherDepartmentCourse], other.Items.Select(item => item.Id));
        Assert.Equal("ERS101", own.Items.Single().CourseCode);
    }

    [Theory]
    [InlineData(AccessRole.Responsible)]
    [InlineData(AccessRole.Assistant)]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.NoRole)]
    public async Task Y2_9_StaffAndRolelessSeeNoEntriesOfOthers(AccessRole role)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedEntriesAsync(host);
        host.As(role);

        var page = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);

        Assert.Empty(page.Items);
    }

    [Fact]
    public void Y2_9_AuditEndpointsRequireAuthenticationAndUndoRequiresManagement()
    {
        var authorize = typeof(AuditController).GetCustomAttributes<AuthorizeAttribute>().Single();
        var undo = typeof(AuditController).GetMethod(nameof(AuditController.Undo))!;

        Assert.Null(authorize.Roles);
        Assert.Equal(RoleNames.Management, undo.GetCustomAttributes<AuthorizeAttribute>().Single().Roles);
        Assert.Contains(typeof(AuditController).GetCustomAttributes(), item => item is AllowSystemAdminAttribute);
        Assert.DoesNotContain(typeof(AuditController).GetMethods().Where(item => item.DeclaringType == typeof(AuditController)), method => method.GetCustomAttributes<AllowAnonymousAttribute>().Any());
    }

    [Fact]
    public async Task ROL_ResponsibleSeesOwnAndOwnAssistantsEntriesOnly()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var fixture = host.Fixture;
        var responsible = fixture.UserId(AccessRole.Responsible);
        var assistant = fixture.UserId(AccessRole.Assistant);
        var otherInstructor = fixture.UserId(AccessRole.NonStaffInstructor);
        var own = Entry("KendiIslemi", "Course", responsible, courseId: fixture.CourseId);
        var assistantOnOwnCourse = Entry("YardimciIslemi", "Course", assistant, courseId: fixture.CourseId);
        var otherOnOwnCourse = Entry("BaskaHocaIslemi", "Course", otherInstructor, courseId: fixture.CourseId);
        var otherOnOtherCourse = Entry("BaskaDers", "Course", otherInstructor, courseId: fixture.OtherCourseId);
        host.Context.AuditEntries.AddRange(own, assistantOnOwnCourse, otherOnOwnCourse, otherOnOtherCourse);
        await host.Context.SaveChangesAsync();
        var query = host.Service<IAuditQueryService>();

        host.As(AccessRole.Responsible);
        var responsiblePage = await query.GetAsync(new AuditEntryQuery(), default);
        host.As(AccessRole.Assistant);
        var assistantPage = await query.GetAsync(new AuditEntryQuery(), default);
        host.As(AccessRole.NonStaffInstructor);
        var otherPage = await query.GetAsync(new AuditEntryQuery(), default);

        Assert.Equivalent(new[] { own.Id, assistantOnOwnCourse.Id }, responsiblePage.Items.Select(item => item.Id));
        Assert.Equal([assistantOnOwnCourse.Id], assistantPage.Items.Select(item => item.Id));
        Assert.Equivalent(new[] { otherOnOwnCourse.Id, otherOnOtherCourse.Id }, otherPage.Items.Select(item => item.Id));
        Assert.All(responsiblePage.Items, item => Assert.False(item.CanUndo));
    }

    [Fact]
    public async Task ROL_SystemAdminSeesOnlyUserRoleAndSettingsActions()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var fixture = host.Fixture;
        var actor = fixture.UserId(AccessRole.SystemAdmin);
        var visible = new[] { AuditActions.UserCreated, AuditActions.DeanGranted, AuditActions.PasswordResetBySystem, AuditActions.AiSettingsTested }
            .Select(action => Entry(action, "User", actor))
            .ToList();
        var hidden = Entry(AuditActions.GradeAdjusted, "GradeAdjustment", actor, courseId: fixture.CourseId);
        host.Context.AuditEntries.AddRange(visible);
        host.Context.AuditEntries.Add(hidden);
        await host.Context.SaveChangesAsync();
        host.As(AccessRole.SystemAdmin);

        var page = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery(), default);

        Assert.Equivalent(visible.Select(item => item.Id), page.Items.Select(item => item.Id));
        Assert.DoesNotContain(page.Items, item => item.Id == hidden.Id);
    }

    [Theory]
    [InlineData(AccessRole.Responsible)]
    [InlineData(AccessRole.Assistant)]
    [InlineData(AccessRole.SystemAdmin)]
    public async Task ROL_NonManagementCannotUndo(AccessRole role)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var fixture = host.Fixture;
        var entry = Entry(AuditActions.GradeAdjusted, "GradeAdjustment", fixture.UserId(role), courseId: fixture.CourseId, facultyId: fixture.OwnFacultyId);
        host.Context.AuditEntries.Add(entry);
        await host.Context.SaveChangesAsync();
        host.As(role);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Deneme gerekçesi" }, default));
    }

    [Fact]
    public async Task Y2_9_FiltersAndPagingApply()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var ids = await SeedEntriesAsync(host);
        host.As(AccessRole.DeanWithoutStaff);
        var query = host.Service<IAuditQueryService>();

        var byCourse = await query.GetAsync(new AuditEntryQuery { CourseId = host.Fixture.CourseId }, default);
        var byAction = await query.GetAsync(new AuditEntryQuery { Action = "FakultedeOlay" }, default);
        var byActor = await query.GetAsync(new AuditEntryQuery { ActorUserId = host.Fixture.UserId(AccessRole.DeanWhoIsStaff) }, default);
        var byType = await query.GetAsync(new AuditEntryQuery { TargetType = "Course" }, default);
        var byDate = await query.GetAsync(new AuditEntryQuery { From = DateTime.UtcNow.AddDays(1) }, default);
        var firstPage = await query.GetAsync(new AuditEntryQuery { Page = 1, PageSize = 2 }, default);
        var secondPage = await query.GetAsync(new AuditEntryQuery { Page = 2, PageSize = 2 }, default);

        Assert.Equal([ids.OwnCourse], byCourse.Items.Select(item => item.Id));
        Assert.Equal([ids.OwnFaculty], byAction.Items.Select(item => item.Id));
        Assert.Equal(3, byActor.TotalCount);
        Assert.Equal(2, byType.TotalCount);
        Assert.Empty(byDate.Items);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Single(secondPage.Items);
        Assert.DoesNotContain(secondPage.Items, item => firstPage.Items.Any(first => first.Id == item.Id));
    }

    [Fact]
    public async Task Y2_9_AuditEntriesAreNeverUpdatedOrDeleted()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var ids = await SeedEntriesAsync(host);
        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Id == ids.OwnFaculty);

        entry.Reason = "değiştirildi";
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Context.SaveChangesAsync());
        host.Context.Entry(entry).State = EntityState.Unchanged;
        host.Context.AuditEntries.Remove(entry);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Context.SaveChangesAsync());
        host.Context.Entry(entry).State = EntityState.Unchanged;

        Assert.Equal(5, await host.Context.AuditEntries.AsNoTracking().CountAsync());
        Assert.Equal("FakultedeOlay", (await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Id == ids.OwnFaculty)).Action);
        Assert.Null((await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Id == ids.OwnFaculty)).Reason);
    }

    [Fact]
    public void Y2_9_ProductionCodeNeverUpdatesOrDeletesAuditEntries()
    {
        var root = FindBackendRoot();
        var pattern = new Regex(@"AuditEntries\s*\.\s*(Remove|RemoveRange|Update|UpdateRange|ExecuteDelete|ExecuteUpdate)|Set<AuditEntry>\(\)\s*\.\s*(Remove|Update|Execute)", RegexOptions.Compiled);
        var offenders = new[] { "SDS.Application", "SDS.Infrastructure", "SDS.Api", "SDS.Domain" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => pattern.IsMatch(File.ReadAllText(path)))
            .ToList();

        Assert.True(Directory.Exists(Path.Combine(root, "SDS.Infrastructure")));
        Assert.Empty(offenders);
    }

    [Fact]
    public async Task Y6_16_GradeAdjustmentUndoWritesInverseEntry()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        var original = await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradeAdjusted);
        host.As(AccessRole.DeanWithoutStaff);

        var undone = await host.Service<IAuditQueryService>().UndoAsync(original.Id, new UndoAuditEntryRequest { Reason = "Yanlış öğrenciye girilmişti" }, default);

        Assert.NotNull(undone);
        Assert.Equal(AuditActions.UndoGradeAdjustment, undone!.Action);
        Assert.Equal(original.Id, undone.ReversesEntryId);
        Assert.Equal("40", undone.OldValue);
        Assert.Equal("100", undone.NewValue);
        Assert.False(undone.CanUndo);
        var result = await host.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == students.StudentOne);
        Assert.Equal(100, result.AdjustedScore);
        var adjustments = await host.Context.GradeAdjustments.AsNoTracking().OrderBy(item => item.CreatedAt).ToListAsync();
        Assert.Equal(2, adjustments.Count);
        Assert.Equal(40, adjustments[0].NewScore);
        Assert.Equal(Reason, adjustments[0].Reason);
        Assert.Equal("Yanlış öğrenciye girilmişti", adjustments[1].Reason);
        Assert.Equal(host.Fixture.UserId(AccessRole.DeanWithoutStaff), adjustments[1].UserId);
        var after = await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Id == original.Id);
        Assert.Equal(original.NewValue, after.NewValue);
        Assert.Equal(original.Reason, after.Reason);
        Assert.Equal(original.CreatedAt, after.CreatedAt);
        var listed = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery { Action = AuditActions.GradeAdjusted }, default);
        Assert.False(listed.Items.Single().CanUndo);
        Assert.Equal(undone.Id, listed.Items.Single().ReversedByEntryId);
    }

    [Fact]
    public async Task Y6_16_UndoTwiceReturns409()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted).Select(item => item.Id).SingleAsync();
        var query = host.Service<IAuditQueryService>();
        await query.UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Geri alındı" }, default);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => query.UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Tekrar" }, default));

        Assert.Equal("Bu işlem daha önce geri alınmış.", error.Message);
        Assert.Equal(1, await host.Context.AuditEntries.CountAsync(item => item.ReversesEntryId == entryId));
    }

    [Fact]
    public async Task Y6_16_UndoRequiresAccessToCourse()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted).Select(item => item.Id).SingleAsync();
        var query = host.Service<IAuditQueryService>();

        foreach (var role in new[] { AccessRole.OtherDepartmentHead, AccessRole.ForeignDean })
        {
            host.As(role);
            Assert.Null(await query.UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Yetkisiz" }, default));
        }
        foreach (var role in new[] { AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.NoRole })
        {
            host.As(role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => query.UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Yetkisiz" }, default));
        }

        Assert.Equal(40, (await host.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == students.StudentOne)).AdjustedScore);
        Assert.Equal(0, await host.Context.AuditEntries.CountAsync(item => item.ReversesEntryId != null));
    }

    [Fact]
    public async Task Y6_16_UndoRequiresReason()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted).Select(item => item.Id).SingleAsync();

        var error = await Assert.ThrowsAsync<ArgumentException>(() => host.Service<IAuditQueryService>().UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "  " }, default));

        Assert.Equal("Geri alma için gerekçe girilmelidir.", error.Message);
    }

    [Fact]
    public async Task Y6_16_UndoIsBlockedWhenALaterAdjustmentExists()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var grades = host.Service<IGradeService>();
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 55, Reason = Reason }, default);
        var firstEntryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted && item.NewValue == "40").Select(item => item.Id).SingleAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(firstEntryId, new UndoAuditEntryRequest { Reason = "Geri alma" }, default));

        Assert.Equal(55, (await host.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == students.StudentOne)).AdjustedScore);
    }

    [Fact]
    public async Task Y6_16_OnlyThreeOperationsAreUndoable()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var constants = typeof(AuditActions).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(string)).Select(field => (string)field.GetValue(null)!).ToList();
        var notUndoable = constants.Where(action => !AuditActions.Undoable.Contains(action)).ToList();
        foreach (var action in notUndoable)
        {
            host.Context.AuditEntries.Add(new AuditEntry { Id = Guid.NewGuid(), Action = action, TargetType = "Exam", TargetId = host.Fixture.ExamId, CourseId = host.Fixture.CourseId, FacultyId = host.Fixture.OwnFacultyId, CreatedAt = DateTime.UtcNow });
        }
        await host.Context.SaveChangesAsync();
        host.As(AccessRole.DeanWithoutStaff);
        var query = host.Service<IAuditQueryService>();

        var listed = await query.GetAsync(new AuditEntryQuery { PageSize = 100 }, default);
        foreach (var entry in listed.Items) Assert.False(entry.CanUndo, entry.Action);
        foreach (var id in host.Context.AuditEntries.Select(item => item.Id).ToList())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => query.UndoAsync(id, new UndoAuditEntryRequest { Reason = "Deneme" }, default));
        }

        var kinds = AuditActions.Undoable.Select(action => action switch
        {
            AuditActions.GradeAdjusted or AuditActions.BonusApplied => "grade",
            AuditActions.CancellationApproved or AuditActions.CancellationRejected => "cancellation",
            _ => "match"
        }).Distinct().OrderBy(item => item).ToList();
        Assert.Equal(["cancellation", "grade", "match"], kinds);
        Assert.Equal(0, await host.Context.AuditEntries.CountAsync(item => item.ReversesEntryId != null));
    }

    [Fact]
    public async Task Y6_16_MatchDecisionUndoRemovesManualMatchAndWritesInverseEntry()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddUnmatchedStudentsAsync();
        var matching = host.Service<IStudentMatchingService>();
        await matching.MarkAbsentAsync(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentThree }, default);
        await matching.IgnoreOpticalAsync(host.Fixture.ExamId, new IgnoreOpticalRequest { OpticalExamRecordId = host.StrayRecordId }, default);
        await matching.CreateManualAsync(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default);
        host.As(AccessRole.DeanWithoutStaff);
        var query = host.Service<IAuditQueryService>();
        var undoable = AuditActions.Undoable.ToList();
        var decisions = await host.Context.AuditEntries.Where(item => undoable.Contains(item.Action)).ToListAsync();

        Assert.Equal(3, decisions.Count);
        foreach (var decision in decisions) await query.UndoAsync(decision.Id, new UndoAuditEntryRequest { Reason = "Eşleştirme yanlıştı" }, default);

        Assert.Empty(await host.Context.StudentMatches.Where(item => item.MatchType == StudentMatchType.Manual).ToListAsync());
        Assert.Equal(3, await host.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.UndoMatchDecision && item.ReversesEntryId != null));
        Assert.Equal(3, await host.Context.StudentMatchAudits.CountAsync(item => item.Action == "UndoDecision"));
        Assert.False((await host.Context.Exams.AsNoTracking().SingleAsync(item => item.Id == host.Fixture.ExamId)).MatchingConfirmed);
    }

    [Fact]
    public async Task Y6_16_ReplacedMatchDecisionIsNotUndoable()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddUnmatchedStudentsAsync();
        var matching = host.Service<IStudentMatchingService>();
        await matching.RunAsync(host.Fixture.ExamId, default);
        var exactOpticalId = await host.Context.StudentMatches.Where(item => item.ImportedStudentId == students.StudentOne).Select(item => item.OpticalExamRecordId!.Value).SingleAsync();
        await matching.CreateManualAsync(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = exactOpticalId }, default);
        var decision = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.MatchCreated);
        host.As(AccessRole.DeanWithoutStaff);

        var listed = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery { Action = AuditActions.MatchCreated }, default);

        Assert.False(listed.Items.Single().CanUndo);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(decision.Id, new UndoAuditEntryRequest { Reason = "Geri alma" }, default));
    }

    [Fact]
    public async Task Y6_16_CancellationRejectionUndoReturnsSuggestionToPending()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var suggestionId = await AddSuggestionAsync(host);
        await host.Service<ICancellationSuggestionService>().RejectAsync(host.Fixture.ExamId, suggestionId, default);
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.CancellationRejected).Select(item => item.Id).SingleAsync();
        host.As(AccessRole.DeanWithoutStaff);

        var undone = await host.Service<IAuditQueryService>().UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Karar yanlış verildi" }, default);

        Assert.Equal(AuditActions.UndoCancellationDecision, undone!.Action);
        var suggestion = await host.Context.QuestionCancellationSuggestions.AsNoTracking().SingleAsync();
        Assert.Equal(CancellationSuggestionStatus.Pending, suggestion.Status);
        Assert.Null(suggestion.DecidedAt);
        Assert.Null(suggestion.DecidedByUserId);
    }

    [Fact]
    public async Task Y6_16_CancellationApprovalUndoRestoresQuestionAndStatus()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var suggestionId = await AddSuggestionAsync(host);
        await host.Service<ICancellationSuggestionService>().ApproveAsync(host.Fixture.ExamId, suggestionId, default);
        var entry = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.CancellationApproved);
        var cancelled = await host.Context.BookletQuestions.AsNoTracking().SingleAsync(item => item.ExamBooklet.BookletCode == "B" && item.DisplayQuestionNumber == 1);
        Assert.Equal(ExamQuestionStatus.Cancelled, cancelled.Status);
        host.As(AccessRole.DeanWhoIsStaff);

        await host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "İptal gereksizdi" }, default);

        var restored = await host.Context.BookletQuestions.AsNoTracking().SingleAsync(item => item.ExamBooklet.BookletCode == "B" && item.DisplayQuestionNumber == 1);
        Assert.Equal(ExamQuestionStatus.Active, restored.Status);
        Assert.Equal(CancellationSuggestionStatus.Pending, (await host.Context.QuestionCancellationSuggestions.AsNoTracking().SingleAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Tekrar" }, default));
    }

    [Fact]
    public async Task Y6_16_UndoneOverrideIsReplacedByRecalculatedScore()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var grades = host.Service<IGradeService>();
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 70, Reason = Reason }, default);
        await UndoLatestAdjustmentAsync(host, "70");
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AA")), default);

        var recalculated = await grades.CalculateAsync(host.Fixture.ExamId, default);

        var row = recalculated!.Rows.Single(item => item.ImportedStudentId == students.StudentOne);
        Assert.Equal(50, row.AdjustedScore);
        Assert.False(row.IsManuallyAdjusted);
        Assert.DoesNotContain(students.StudentOne, recalculated.ManuallyAdjustedStudentIds!);
        Assert.Equal(2, await host.Context.GradeAdjustments.CountAsync());
    }

    [Fact]
    public async Task Y6_16_UndoingLastOfTwoOverridesKeepsEarlierOverride()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddScoredExamAsync();
        var grades = host.Service<IGradeService>();
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
        await grades.UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 55, Reason = Reason }, default);
        await UndoLatestAdjustmentAsync(host, "55");
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AA")), default);

        var recalculated = await grades.CalculateAsync(host.Fixture.ExamId, default);

        var row = recalculated!.Rows.Single(item => item.ImportedStudentId == students.StudentOne);
        Assert.Equal(40, row.AdjustedScore);
        Assert.True(row.IsManuallyAdjusted);
        Assert.Equal(3, await host.Context.GradeAdjustments.CountAsync());
    }

    [Fact]
    public async Task Y6_16_MatchUndoAfterLaterDecisionOnSameMatchReturns409()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddUnmatchedStudentsAsync();
        var matching = host.Service<IStudentMatchingService>();
        await matching.MarkAbsentAsync(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentThree }, default);
        var firstEntryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.MatchAbsent).Select(item => item.Id).SingleAsync();
        await matching.MarkAbsentAsync(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentThree }, default);

        await AssertMatchUndoRejectedAsync(host, firstEntryId);
    }

    [Fact]
    public async Task Y6_16_ManualMatchUndoAfterLaterAbsentDecisionReturns409()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var students = await host.AddUnmatchedStudentsAsync();
        var matching = host.Service<IStudentMatchingService>();
        await matching.CreateManualAsync(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default);
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.MatchCreated).Select(item => item.Id).SingleAsync();
        var match = await host.Context.StudentMatches.SingleAsync(item => item.ImportedStudentId == students.StudentTwo);
        match.OpticalExamRecordId = null;
        await host.Context.SaveChangesAsync();
        await matching.MarkAbsentAsync(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentTwo }, default);

        await AssertMatchUndoRejectedAsync(host, entryId);
    }

    private static async Task AssertMatchUndoRejectedAsync(AuditScenarioHost host, Guid entryId)
    {
        var matchesBefore = await host.Context.StudentMatches.AsNoTracking().CountAsync();
        var auditsBefore = await host.Context.StudentMatchAudits.AsNoTracking().CountAsync();
        host.As(AccessRole.DeanWithoutStaff);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service<IAuditQueryService>().UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Geri alma" }, default));

        Assert.Equal("Eşleştirme kararı sonradan değiştirildiği için geri alınamaz.", error.Message);
        Assert.Equal(matchesBefore, await host.Context.StudentMatches.AsNoTracking().CountAsync());
        Assert.Equal(auditsBefore, await host.Context.StudentMatchAudits.AsNoTracking().CountAsync());
        Assert.Equal(0, await host.Context.AuditEntries.CountAsync(item => item.ReversesEntryId != null));
    }

    private static async Task UndoLatestAdjustmentAsync(AuditScenarioHost host, string newValue)
    {
        var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted && item.NewValue == newValue).Select(item => item.Id).SingleAsync();
        host.As(AccessRole.DeanWithoutStaff);
        await host.Service<IAuditQueryService>().UndoAsync(entryId, new UndoAuditEntryRequest { Reason = "Geri alındı" }, default);
        host.As(AccessRole.DeanWhoIsStaff);
    }

    private static async Task<Guid> AddSuggestionAsync(AuditScenarioHost host)
    {
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
        var suggestion = new QuestionCancellationSuggestion { Id = Guid.NewGuid(), ExamId = host.Fixture.ExamId, SourceBookletCode = "A", SourceQuestionNumber = 1, TargetBookletCode = "B", TargetQuestionNumber = 1, Policy = QuestionCancellationPolicy.AwardFullPoints, Status = CancellationSuggestionStatus.Pending, CreatedAt = DateTime.UtcNow };
        host.Context.QuestionCancellationSuggestions.Add(suggestion);
        await host.Context.SaveChangesAsync();
        return suggestion.Id;
    }

    private static async Task<SeededIds> SeedEntriesAsync(AuditScenarioHost host)
    {
        var fixture = host.Fixture;
        var actor = fixture.UserId(AccessRole.DeanWhoIsStaff);
        var ownFaculty = Entry("FakultedeOlay", "Faculty", actor, facultyId: fixture.OwnFacultyId);
        var ownCourse = Entry("DersteOlay", "Course", actor, facultyId: fixture.OwnFacultyId, courseId: fixture.CourseId);
        var otherDepartmentCourse = Entry("BaskaBolumDersi", "Course", actor, facultyId: fixture.OwnFacultyId, courseId: fixture.OtherCourseId);
        var foreignFaculty = Entry("YabanciFakulte", "Faculty", null, facultyId: fixture.ForeignFacultyId);
        var system = Entry("SistemOlayi", "Term", null);
        host.Context.AuditEntries.AddRange(ownFaculty, ownCourse, otherDepartmentCourse, foreignFaculty, system);
        await host.Context.SaveChangesAsync();
        return new SeededIds(ownFaculty.Id, ownCourse.Id, otherDepartmentCourse.Id, foreignFaculty.Id, system.Id);
    }

    private static AuditEntry Entry(string action, string targetType, Guid? actor, Guid? facultyId = null, Guid? courseId = null)
    {
        return new AuditEntry { Id = Guid.NewGuid(), Action = action, TargetType = targetType, ActorUserId = actor, FacultyId = facultyId, CourseId = courseId, CreatedAt = DateTime.UtcNow };
    }

    private static string FindBackendRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "SDS.Infrastructure"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Backend kaynak dizini bulunamadı.");
    }

    private sealed record SeededIds(Guid OwnFaculty, Guid OwnCourse, Guid OtherDepartmentCourse, Guid ForeignFaculty, Guid System);
}
