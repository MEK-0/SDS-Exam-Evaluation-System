// M11: ders raporunun bölüm başkanlığına gönderim akışını, yönetim görünürlüğünü, yazma kilidini ve dönem etkileşimini doğrular.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AssessmentPlans;
using SDS.Application.Courses;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.Organization;
using SDS.Application.ReportSubmissions;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ReportSubmissionTests
{
    private const string Student = "111111111";
    private const string Reason = "Maddi hata düzeltmesi";

    private sealed record Setup(TermPolicyFixture Fixture, Guid FinalExamId, Guid StudentId, FixedUser Responsible, FixedUser Head, FixedUser Dean, FixedUser Assistant, FixedUser SecondResponsible) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Fixture.DisposeAsync();
    }

    private static async Task<Setup> CreateAsync()
    {
        var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, (Student, 50m));
        var finalId = await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Final, (Student, 50m));
        var studentId = await fixture.Context.ImportedStudents.AsNoTracking().Where(item => item.ExamImport.ExamId == finalId).Select(item => item.Id).SingleAsync();
        var dean = await AddUserAsync(fixture, "dekan", user => fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = fixture.FacultyId }));
        var assistant = await AddUserAsync(fixture, "yardimci", user => fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = fixture.CourseId, UserId = user.Id, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow }));
        var second = await AddUserAsync(fixture, "ikinci-sorumlu", user => fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = fixture.CourseId, UserId = user.Id, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow }));
        return new Setup(fixture, finalId, studentId, new FixedUser(fixture.UserId, UserRole.Instructor), fixture.Head, dean, assistant, second);
    }

    private static async Task<FixedUser> AddUserAsync(TermPolicyFixture fixture, string name, Action<User> link)
    {
        var user = new User { Id = Guid.NewGuid(), Username = name + "-" + Guid.NewGuid(), DisplayName = name, CreatedAt = DateTime.UtcNow };
        fixture.Context.Users.Add(user);
        link(user);
        await fixture.Context.SaveChangesAsync();
        return new FixedUser(user.Id, UserRole.Instructor);
    }

    private static CourseReportSubmissionService Submissions(Setup setup, ICurrentUser user)
    {
        var context = setup.Fixture.Context;
        return new CourseReportSubmissionService(context, user, new AccessPolicy(context, user), new AuditLog(context, user));
    }

    private static TermAnalysisService TermAnalysis(Setup setup, ICurrentUser user) => new(setup.Fixture.Context, new AccessPolicy(setup.Fixture.Context, user));

    private static GradeService Grades(Setup setup, ICurrentUser user) => new(setup.Fixture.Context, user, new AccessPolicy(setup.Fixture.Context, user), new AuditLog(setup.Fixture.Context, user));

    private static async Task<Guid> OtherDepartmentIdAsync(Setup setup)
    {
        var other = new Department { Id = Guid.NewGuid(), FacultyId = setup.Fixture.FacultyId, Name = "Başka Bölüm" };
        setup.Fixture.Context.Departments.Add(other);
        await setup.Fixture.Context.SaveChangesAsync();
        return other.Id;
    }

    private static async Task<ReportSubmissionStatus> StatusAsync(Setup setup)
    {
        var row = await setup.Fixture.Context.CourseReportSubmissions.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == setup.Fixture.CourseId);
        return row?.Status ?? ReportSubmissionStatus.Draft;
    }

    private static async Task ForceStatusAsync(Setup setup, ReportSubmissionStatus status)
    {
        var context = setup.Fixture.Context;
        var row = await context.CourseReportSubmissions.SingleOrDefaultAsync(item => item.CourseId == setup.Fixture.CourseId);
        if (row is null)
        {
            row = new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = setup.Fixture.CourseId };
            context.CourseReportSubmissions.Add(row);
        }
        row.Status = status;
        row.SubmittedAt = status is ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted ? DateTime.UtcNow : null;
        row.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task M11_DraftReportIsHiddenFromManagementUntilSubmitted()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        foreach (var manager in new ICurrentUser[] { setup.Head, setup.Dean })
        {
            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => TermAnalysis(setup, manager).GetAsync(setup.Fixture.CourseId, default));
            Assert.Equal(ReportSubmissionMessages.NotSubmitted, exception.Message);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new AnalysisService(context, new AccessPolicy(context, manager)).GetAsync(setup.FinalExamId, null, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Grades(setup, manager).GetAsync(setup.FinalExamId, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new CourseReportService(context, new AccessPolicy(context, manager)).GetStudentsAsync(setup.Fixture.CourseId, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new CourseFileService(context, new AccessPolicy(context, manager), new AuditLog(context, manager)).GetEvaluationAsync(setup.Fixture.CourseId, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => TermAnalysis(setup, manager).ExportAsync(setup.Fixture.CourseId, ReportFormat.Pdf, default));
        }
        Assert.NotNull(await TermAnalysis(setup, setup.Responsible).GetAsync(setup.Fixture.CourseId, default));
        Assert.NotNull(await Grades(setup, setup.Assistant).GetAsync(setup.FinalExamId, default));

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        foreach (var manager in new ICurrentUser[] { setup.Head, setup.Dean })
        {
            Assert.NotNull(await TermAnalysis(setup, manager).GetAsync(setup.Fixture.CourseId, default));
            Assert.NotNull(await new AnalysisService(context, new AccessPolicy(context, manager)).GetAsync(setup.FinalExamId, null, default));
            Assert.NotNull(await Grades(setup, manager).GetAsync(setup.FinalExamId, default));
            Assert.NotNull(await new CourseReportService(context, new AccessPolicy(context, manager)).GetStudentsAsync(setup.Fixture.CourseId, default));
            Assert.NotNull(await new CourseFileService(context, new AccessPolicy(context, manager), new AuditLog(context, manager)).GetEvaluationAsync(setup.Fixture.CourseId, default));
            Assert.NotEmpty((await TermAnalysis(setup, manager).ExportAsync(setup.Fixture.CourseId, ReportFormat.Pdf, default))!.Content);
        }

        await Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Yorum eksik" }, default);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => TermAnalysis(setup, setup.Head).GetAsync(setup.Fixture.CourseId, default));
    }

    [Fact]
    public async Task M11_ExamReportInfoReadFollowsReportVisibility()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        ExamReportInfoService Info(ICurrentUser user) => new(context, new AccessPolicy(context, user), new AuditLog(context, user));

        foreach (var manager in new ICurrentUser[] { setup.Head, setup.Dean })
        {
            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Info(manager).GetAsync(setup.FinalExamId, default));
            Assert.Equal(ReportSubmissionMessages.NotSubmitted, exception.Message);
        }
        Assert.NotNull(await Info(setup.Responsible).GetAsync(setup.FinalExamId, default));

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);
        Assert.NotNull(await Info(setup.Head).GetAsync(setup.FinalExamId, default));

        await Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Yorum eksik" }, default);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Info(setup.Head).GetAsync(setup.FinalExamId, default));
        Assert.NotNull(await Info(setup.Responsible).GetAsync(setup.FinalExamId, default));
    }

    [Fact]
    public async Task M11_CourseListAndStatusStayVisibleToManagementInDraft()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        var courses = new CourseService(context, setup.Head, new AccessPolicy(context, setup.Head), new AuditLog(context, setup.Head));

        var course = await courses.GetCourseAsync(setup.Fixture.CourseId, default);

        Assert.NotNull(course);
        Assert.Equal(ReportSubmissionStatus.Draft, course!.ReportStatus);
        Assert.False(course.CanSubmitReport);
        var state = await Submissions(setup, setup.Head).GetAsync(setup.Fixture.CourseId, default);
        Assert.Equal(ReportSubmissionStatus.Draft, state!.Status);
        Assert.False(state.CanReview);
    }

    [Fact]
    public async Task M11_AssistantCannotSubmitAndOutsiderSeesNothing()
    {
        await using var setup = await CreateAsync();
        var outsider = await AddUserAsync(setup.Fixture, "baskasi", _ => { });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Submissions(setup, setup.Assistant).SubmitAsync(setup.Fixture.CourseId, default));
        Assert.Null(await Submissions(setup, outsider).SubmitAsync(setup.Fixture.CourseId, default));
        Assert.Equal(ReportSubmissionStatus.Draft, await StatusAsync(setup));
        var assistantView = await Submissions(setup, setup.Assistant).GetAsync(setup.Fixture.CourseId, default);
        Assert.False(assistantView!.CanSubmit);
    }

    [Fact]
    public async Task M11_AnyResponsibleCanSubmitAndWithdraw()
    {
        await using var setup = await CreateAsync();

        var submitted = await Submissions(setup, setup.SecondResponsible).SubmitAsync(setup.Fixture.CourseId, default);
        Assert.Equal(ReportSubmissionStatus.Submitted, submitted!.Status);
        Assert.True(submitted.CanWithdraw);

        var withdrawn = await Submissions(setup, setup.Responsible).WithdrawAsync(setup.Fixture.CourseId, default);
        Assert.Equal(ReportSubmissionStatus.Draft, withdrawn!.Status);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Submissions(setup, setup.Assistant).WithdrawAsync(setup.Fixture.CourseId, default));
    }

    [Fact]
    public async Task M11_SubmitIsRejectedWhenTermEvaluationIsNotReady()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, (Student, 50m));
        var responsible = new FixedUser(fixture.UserId, UserRole.Instructor);
        var service = new CourseReportSubmissionService(fixture.Context, responsible, new AccessPolicy(fixture.Context, responsible), new AuditLog(fixture.Context, responsible));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(fixture.CourseId, default));

        Assert.Contains("Final", exception.Message);
        Assert.False(await fixture.Context.CourseReportSubmissions.AnyAsync());
    }

    [Fact]
    public async Task M11_SubmittedReportBlocksWritesAndWithdrawOrRevisionReopensThem()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        var service = Submissions(setup, setup.Responsible);
        var grades = Grades(setup, setup.Responsible);
        var courses = new CourseService(context, setup.Responsible, new AccessPolicy(context, setup.Responsible), new AuditLog(context, setup.Responsible));
        var files = new CourseFileService(context, new AccessPolicy(context, setup.Responsible), new AuditLog(context, setup.Responsible));
        var outcomes = new LearningOutcomeService(context, new AccessPolicy(context, setup.Responsible), new AuditLog(context, setup.Responsible));
        await service.SubmitAsync(setup.Fixture.CourseId, default);

        async Task AssertLockedAsync()
        {
            var grade = await Assert.ThrowsAsync<InvalidOperationException>(() => grades.UpdateAsync(setup.FinalExamId, setup.StudentId, new UpdateGradeRequest { AdjustedScore = 80, Reason = Reason }, default));
            Assert.Equal(ReportSubmissionMessages.Locked, grade.Message);
            var plan = await Assert.ThrowsAsync<InvalidOperationException>(() => courses.SaveAssessmentPlanAsync(setup.Fixture.CourseId, new SaveAssessmentPlanRequest { MidtermWeight = 30, FinalWeight = 70, Reason = Reason }, default));
            Assert.Equal(ReportSubmissionMessages.Locked, plan.Message);
            var evaluation = await Assert.ThrowsAsync<InvalidOperationException>(() => files.SaveEvaluationAsync(setup.Fixture.CourseId, new SaveCourseEvaluationRequest { Measures = "Ek saat" }, default));
            Assert.Equal(ReportSubmissionMessages.Locked, evaluation.Message);
            var outcome = await Assert.ThrowsAsync<InvalidOperationException>(() => outcomes.CreateOutcomeAsync(setup.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Yeni çıktı" }, default));
            Assert.Equal(ReportSubmissionMessages.Locked, outcome.Message);
        }

        await AssertLockedAsync();

        await service.WithdrawAsync(setup.Fixture.CourseId, default);
        await grades.UpdateAsync(setup.FinalExamId, setup.StudentId, new UpdateGradeRequest { AdjustedScore = 80, Reason = Reason }, default);
        await service.SubmitAsync(setup.Fixture.CourseId, default);
        await AssertLockedAsync();

        await Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Not düzeltin" }, default);
        await grades.UpdateAsync(setup.FinalExamId, setup.StudentId, new UpdateGradeRequest { AdjustedScore = 70, Reason = Reason }, default);
        await files.SaveEvaluationAsync(setup.Fixture.CourseId, new SaveCourseEvaluationRequest { Measures = "Ek saat" }, default);

        await service.SubmitAsync(setup.Fixture.CourseId, default);
        await Submissions(setup, setup.Head).AcceptAsync(setup.Fixture.CourseId, default);
        await AssertLockedAsync();
    }

    [Fact]
    public async Task M11_RevisionRequiresReason()
    {
        await using var setup = await CreateAsync();
        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);
        var head = Submissions(setup, setup.Head);

        await Assert.ThrowsAsync<ArgumentException>(() => head.RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "   " }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => head.RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = string.Empty }, default));

        Assert.Equal(ReportSubmissionStatus.Submitted, await StatusAsync(setup));
        var revised = await head.RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "  Sonuçları açıklayın  " }, default);
        Assert.Equal("Sonuçları açıklayın", revised!.RevisionNote);
        Assert.Equal(ReportSubmissionStatus.RevisionRequested, revised.Status);
    }

    [Fact]
    public async Task M11_OnlyThatDepartmentsHeadMayReview()
    {
        await using var setup = await CreateAsync();
        var otherDepartment = await OtherDepartmentIdAsync(setup);
        var otherHead = await AddUserAsync(setup.Fixture, "baska-baskan", user => setup.Fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = otherDepartment }));
        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        Assert.Null(await Submissions(setup, otherHead).AcceptAsync(setup.Fixture.CourseId, default));
        Assert.Null(await Submissions(setup, otherHead).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Not" }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Submissions(setup, setup.Dean).AcceptAsync(setup.Fixture.CourseId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Submissions(setup, setup.Dean).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Not" }, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Submissions(setup, setup.Responsible).AcceptAsync(setup.Fixture.CourseId, default));
        Assert.Equal(ReportSubmissionStatus.Submitted, await StatusAsync(setup));
    }

    [Fact]
    public async Task M11_AcceptedReportCannotBeWithdrawnButHeadCanReopenIt()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);
        await Submissions(setup, setup.Head).AcceptAsync(setup.Fixture.CourseId, default);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Submissions(setup, setup.Responsible).WithdrawAsync(setup.Fixture.CourseId, default));
        Assert.Equal(ReportSubmissionStatus.Accepted, await StatusAsync(setup));

        var reopened = await Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Hata bulundu" }, default);

        Assert.Equal(ReportSubmissionStatus.RevisionRequested, reopened!.Status);
        var entry = await context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.ReportAcceptanceReopened);
        Assert.Equal("Accepted", entry.OldValue);
        Assert.Equal("Hata bulundu", entry.Reason);
        Assert.Equal(setup.Fixture.CourseId, entry.CourseId);
        var history = reopened.History.Select(item => (item.From, item.To)).ToList();
        Assert.Contains((ReportSubmissionStatus.Accepted, ReportSubmissionStatus.RevisionRequested), history);
        Assert.Equal(3, history.Count);
        Assert.All(reopened.History, item => Assert.False(string.IsNullOrEmpty(item.ActorName)));
    }

    [Fact]
    public async Task M11_EveryTransitionWritesItsAuditAction()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        var teacher = Submissions(setup, setup.Responsible);
        var head = Submissions(setup, setup.Head);

        await teacher.SubmitAsync(setup.Fixture.CourseId, default);
        await teacher.WithdrawAsync(setup.Fixture.CourseId, default);
        await teacher.SubmitAsync(setup.Fixture.CourseId, default);
        await head.RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Düzeltin" }, default);
        await teacher.SubmitAsync(setup.Fixture.CourseId, default);
        await head.AcceptAsync(setup.Fixture.CourseId, default);

        var actions = await context.AuditEntries.AsNoTracking().Select(item => item.Action).ToListAsync();
        Assert.Equal(3, actions.Count(item => item == AuditActions.ReportSubmitted));
        Assert.Contains(AuditActions.ReportWithdrawn, actions);
        Assert.Contains(AuditActions.ReportRevisionRequested, actions);
        Assert.Contains(AuditActions.ReportAccepted, actions);
        Assert.Equal(6, await context.CourseReportTransitions.CountAsync());
    }

    [Theory]
    [InlineData(TermStatus.Closed)]
    [InlineData(TermStatus.Archived)]
    public async Task M11_ClosedOrArchivedTermFreezesEveryTransition(TermStatus termStatus)
    {
        await using var setup = await CreateAsync();
        await ForceStatusAsync(setup, ReportSubmissionStatus.Submitted);
        await setup.Fixture.SetTermStatusAsync(setup.Fixture.TermId, termStatus);
        var note = new RequestReportRevisionRequest { Note = "Not" };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Submissions(setup, setup.Responsible).WithdrawAsync(setup.Fixture.CourseId, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, note, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Submissions(setup, setup.Head).AcceptAsync(setup.Fixture.CourseId, default));
        await ForceStatusAsync(setup, ReportSubmissionStatus.Draft);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default));

        Assert.Equal(ReportSubmissionStatus.Draft, await StatusAsync(setup));
        Assert.Empty(await setup.Fixture.Context.CourseReportTransitions.ToListAsync());
        var view = await Submissions(setup, setup.Responsible).GetAsync(setup.Fixture.CourseId, default);
        Assert.False(view!.CanSubmit);
    }

    [Fact]
    public async Task M11_PendingReviewCountOnlyCountsSubmittedReportsInHeadDepartment()
    {
        await using var setup = await CreateAsync();
        var otherDepartment = await OtherDepartmentIdAsync(setup);
        var otherHead = await AddUserAsync(setup.Fixture, "baska-baskan", user => setup.Fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = otherDepartment }));

        Assert.Equal(0, await Submissions(setup, setup.Head).GetPendingReviewCountAsync(default));
        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        Assert.Equal(1, await Submissions(setup, setup.Head).GetPendingReviewCountAsync(default));
        Assert.Equal(0, await Submissions(setup, otherHead).GetPendingReviewCountAsync(default));
        Assert.Equal(0, await Submissions(setup, setup.Responsible).GetPendingReviewCountAsync(default));
        await Submissions(setup, setup.Head).AcceptAsync(setup.Fixture.CourseId, default);
        Assert.Equal(0, await Submissions(setup, setup.Head).GetPendingReviewCountAsync(default));
    }

    [Fact]
    public async Task M11_CourseResponseCarriesSubmitFlagsAndRevisionNote()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        CourseService CoursesFor(ICurrentUser user) => new(context, user, new AccessPolicy(context, user), new AuditLog(context, user));

        var draft = (await CoursesFor(setup.Responsible).GetCourseAsync(setup.Fixture.CourseId, default))!;
        Assert.True(draft.CanSubmitReport);
        Assert.False(draft.CanWithdrawReport);
        Assert.False(draft.ReportLocked);
        Assert.True(draft.CanEdit);
        Assert.False((await CoursesFor(setup.Assistant).GetCourseAsync(setup.Fixture.CourseId, default))!.CanSubmitReport);

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);
        var sent = (await CoursesFor(setup.Responsible).GetCourseAsync(setup.Fixture.CourseId, default))!;
        Assert.Equal(ReportSubmissionStatus.Submitted, sent.ReportStatus);
        Assert.False(sent.CanSubmitReport);
        Assert.True(sent.CanWithdrawReport);
        Assert.False(sent.CanEdit);
        Assert.True(sent.ReportLocked);
        Assert.False((await CoursesFor(setup.Head).GetCourseAsync(setup.Fixture.CourseId, default))!.ReportLocked);
        Assert.NotNull(sent.ReportSubmittedAt);

        await Submissions(setup, setup.Head).RequestRevisionAsync(setup.Fixture.CourseId, new RequestReportRevisionRequest { Note = "Eksik özet" }, default);
        var revision = (await CoursesFor(setup.Responsible).GetCourseAsync(setup.Fixture.CourseId, default))!;
        Assert.Equal("Eksik özet", revision.ReportRevisionNote);
        Assert.True(revision.CanSubmitReport);
        Assert.True(revision.CanEdit);
    }

    [Fact]
    public async Task M11_ClosePreviewListsCoursesWhoseReportIsNotSent()
    {
        await using var setup = await CreateAsync();
        var preview = (await setup.Fixture.Organization.GetClosePreviewAsync(setup.Fixture.TermId, default))!;
        Assert.Single(preview.UnsubmittedCourses!);

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        preview = (await setup.Fixture.Organization.GetClosePreviewAsync(setup.Fixture.TermId, default))!;
        Assert.Empty(preview.UnsubmittedCourses!);
        var closed = await setup.Fixture.Organization.ChangeTermStatusAsync(setup.Fixture.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default);
        Assert.Equal(TermStatus.Closed, closed!.Status);
    }

    [Fact]
    public async Task M11_DepartmentZipAndPdfOnlyIncludeSubmittedCourses()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        DepartmentEvaluationService Evaluations(ICurrentUser user) => new(context, new AccessPolicy(context, user), new AuditLog(context, user));
        var termId = setup.Fixture.TermId;
        var departmentId = setup.Fixture.DepartmentId;

        var draftList = (await Evaluations(setup.Head).GetAsync(departmentId, termId, default))!.Courses.Single();
        Assert.Equal(ReportSubmissionStatus.Draft, draftList.ReportStatus);
        Assert.True(draftList.CanReview);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Evaluations(setup.Head).ExportCoursePdfAsync(departmentId, termId, setup.Fixture.CourseId, default));
        var draftZip = await ReadZipAsync((await Evaluations(setup.Head).ExportZipAsync(departmentId, termId, default))!);
        Assert.Equal(["eksikler.txt"], draftZip.Keys.ToArray());
        Assert.Contains("Taslak", draftZip["eksikler.txt"]);

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        var sent = (await Evaluations(setup.Head).GetAsync(departmentId, termId, default))!.Courses.Single();
        Assert.Equal(ReportSubmissionStatus.Submitted, sent.ReportStatus);
        Assert.NotNull(sent.SubmittedAt);
        Assert.NotEmpty((await Evaluations(setup.Head).ExportCoursePdfAsync(departmentId, termId, setup.Fixture.CourseId, default))!.Content);
        var sentZip = await ReadZipAsync((await Evaluations(setup.Head).ExportZipAsync(departmentId, termId, default))!);
        Assert.Equal(["ARS101-donem-degerlendirmesi.pdf"], sentZip.Keys.ToArray());
    }

    [Fact]
    public async Task M11_ManagementReportsOnlyUseSubmittedCoursesAndShowTheCount()
    {
        await using var setup = await CreateAsync();
        var context = setup.Fixture.Context;
        ManagementReportService Reports(ICurrentUser user) => new(context, new AccessPolicy(context, user));
        var termId = setup.Fixture.TermId;

        var draft = (await Reports(setup.Head).GetDepartmentAsync(setup.Fixture.DepartmentId, termId, default))!;
        Assert.Empty(draft.Courses);
        Assert.Equal((0, 1), (draft.SubmittedCourseCount, draft.TotalCourseCount));
        var draftFaculty = (await Reports(setup.Dean).GetFacultyAsync(setup.Fixture.FacultyId, termId, default))!;
        Assert.Equal((0, 1), (draftFaculty.SubmittedCourseCount, draftFaculty.TotalCourseCount));
        Assert.Equal(0, draftFaculty.Totals.CourseCount);

        await Submissions(setup, setup.Responsible).SubmitAsync(setup.Fixture.CourseId, default);

        var sent = (await Reports(setup.Head).GetDepartmentAsync(setup.Fixture.DepartmentId, termId, default))!;
        Assert.Single(sent.Courses);
        Assert.Equal((1, 1), (sent.SubmittedCourseCount, sent.TotalCourseCount));
        var sentFaculty = (await Reports(setup.Dean).GetFacultyAsync(setup.Fixture.FacultyId, termId, default))!;
        Assert.Equal(1, sentFaculty.Totals.CourseCount);
        var file = (await Reports(setup.Head).ExportDepartmentAsync(setup.Fixture.DepartmentId, termId, ReportFormat.Xlsx, default))!;
        Assert.NotEmpty(file.Content);
    }

    private static async Task<System.Collections.Generic.Dictionary<string, string>> ReadZipAsync(ReportFile file)
    {
        using var stream = new MemoryStream(file.Content);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entries = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            entries[entry.FullName] = entry.FullName.EndsWith(".txt", StringComparison.Ordinal) ? await reader.ReadToEndAsync() : string.Empty;
        }
        return entries;
    }
}
