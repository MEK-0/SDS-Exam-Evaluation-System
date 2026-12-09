// Taslak sınav silmeyi sınar: yetim kayıt kalmaması, tamamlanmış sınav ve kapalı dönem reddi, yetki, denetim kaydı ve bileşen notunun beklemeden çıkması.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.AnswerKeys;
using SDS.Application.Exams;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ExamDeletionTests
{
    [Fact]
    public async Task SIL1_FullDraftIsDeletedWithoutOrphanRecords()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var examId = host.Fixture.ExamId;
        await FillDraftAsync(host);
        var otherExamId = await host.AddOpenEndedExamAsync(true);
        var before = await CountsAsync(host);
        Assert.All(before.Where(item => item.Key != "Exams"), item => Assert.True(item.Value > 0, $"{item.Key} dolu olmalı"));

        await host.ActAsync(() => host.Controller<ExamsController>().DeleteExam(examId, default));

        host.Context.ChangeTracker.Clear();
        var after = await CountsAsync(host);
        Assert.False(await host.Context.Exams.AnyAsync(item => item.Id == examId));
        Assert.True(await host.Context.Exams.AnyAsync(item => item.Id == otherExamId));
        Assert.Equal(1, after["Exams"]);
        Assert.Equal(1, after["ExamImports"]);
        Assert.Equal(1, after["ImportedStudents"]);
        Assert.All(after.Where(item => item.Key is not ("Exams" or "ExamImports" or "ImportedStudents")), item => Assert.Equal(0, item.Value));
    }

    [Fact]
    public async Task SIL2_DeletionIsAuditedWithExamSummaryAndCourse()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var examId = host.Fixture.ExamId;

        await host.ActAsync(() => host.Controller<ExamsController>().DeleteExam(examId, default));

        var entry = await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.ExamDeleted);
        Assert.Equal(examId, entry.TargetId);
        Assert.Equal(host.Fixture.CourseId, entry.CourseId);
        Assert.Equal("Midterm/MultipleChoice/-", entry.OldValue);
        Assert.Equal(1, host.Outcome!.AuditEntriesAdded);
        Assert.Empty(host.Outcome.UnauditedProtectedWrites);
    }

    [Fact]
    public async Task SIL3_CompletedExamCannotBeDeleted()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var exam = await host.Context.Exams.SingleAsync(item => item.Id == host.Fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        await host.Context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.Controller<ExamsController>().DeleteExam(host.Fixture.ExamId, default));

        Assert.Equal("Tamamlanmış sınav silinemez; not değişikliği için gerekçeli düzeltme kullanın.", exception.Message);
        Assert.True(await host.Context.Exams.AnyAsync(item => item.Id == host.Fixture.ExamId));
        Assert.Empty(host.Context.AuditEntries.Where(item => item.Action == AuditActions.ExamDeleted));
    }

    [Theory]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.ForeignDean)]
    [InlineData(AccessRole.NoRole)]
    [InlineData(AccessRole.OwnDepartmentHead)]
    public async Task SIL4_UserWithoutCourseEditAccessGetsNotFoundAndNothingIsDeleted(AccessRole role)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(role);

        var result = await host.Controller<ExamsController>().DeleteExam(host.Fixture.ExamId, default);

        Assert.IsType<NotFoundObjectResult>(result.Result);
        Assert.True(await host.Context.Exams.AnyAsync(item => item.Id == host.Fixture.ExamId));
        Assert.Empty(host.Context.AuditEntries.Where(item => item.Action == AuditActions.ExamDeleted));
    }

    [Fact]
    public async Task SIL5_UnknownExamGetsNotFound()
    {
        await using var host = await AuditScenarioHost.CreateAsync();

        var result = await host.Controller<ExamsController>().DeleteExam(Guid.NewGuid(), default);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(TermStatus.Closed, "apalı")]
    [InlineData(TermStatus.Archived, "rşiv")]
    public async Task SIL6_DeletionIsRejectedWhenTermIsNotOpen(TermStatus status, string messagePart)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var term = await host.Context.Terms.SingleAsync(item => item.Id == host.Fixture.TermId);
        term.Status = status;
        await host.Context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.Controller<ExamsController>().DeleteExam(host.Fixture.ExamId, default));

        Assert.Contains(messagePart, exception.Message);
        Assert.True(await host.Context.Exams.AnyAsync(item => item.Id == host.Fixture.ExamId));
    }

    [Fact]
    public async Task SIL7_ComponentScoreIsNoLongerPendingAfterDraftIsDeleted()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        await AssessmentPlanFixture.AddExamAsync(setup, ExamType.Midterm, ExamStatus.Completed, 0, new Entry("111111111", 70m));
        await AssessmentPlanFixture.AddExamAsync(setup, ExamType.Final, ExamStatus.Completed, 2, new Entry("111111111", 80m));
        var draftId = await AssessmentPlanFixture.AddExamAsync(setup, ExamType.Midterm, ExamStatus.Draft, 1, new Entry("111111111", null, GradeStatus.NotEntered));
        var exams = new ExamService(setup.Context, new AccessPolicy(setup.Context, setup.Dean), new AuditLog(setup.Context, setup.Dean));
        var student = await AssessmentPlanFixture.StudentAsync(setup, "111111111");
        Assert.Null(student.MidtermScore);

        Assert.True(await exams.DeleteExamAsync(draftId, default));

        setup.Context.ChangeTracker.Clear();
        var afterDelete = await AssessmentPlanFixture.StudentAsync(setup, "111111111");
        Assert.Equal(70m, afterDelete.MidtermScore);
    }

    private static async Task FillDraftAsync(AuditScenarioHost host)
    {
        await host.AddScoredExamAsync();
        var examId = host.Fixture.ExamId;
        await host.Service<IAnswerKeyService>().UpdateAsync(examId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
        await host.Service<IGradeService>().CalculateAsync(examId, default);
        var context = host.Context;
        var students = await context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).OrderBy(item => item.StudentNumber).ToListAsync();
        var key = await context.ExamAnswerKeys.Include(item => item.Booklets).Include(item => item.Questions).SingleAsync(item => item.ExamId == examId);
        var booklets = key.Booklets.OrderBy(item => item.BookletCode).ToList();
        var results = await context.ExamResults.Where(item => item.ExamId == examId).OrderBy(item => item.ImportedStudentId).ToListAsync();
        var import = await context.ExamImports.SingleAsync(item => item.ExamId == examId);
        var userId = host.Fixture.UserId(AccessRole.DeanWhoIsStaff);
        context.BookletQuestionMappings.Add(new BookletQuestionMapping { Id = Guid.NewGuid(), ExamId = examId, ReferenceBookletId = booklets[0].Id, BookletId = booklets[1].Id, ReferenceQuestionNumber = 1, BookletQuestionNumber = 2 });
        context.StudentQuestionScores.Add(new StudentQuestionScore { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = students[0].Id, ExamQuestionId = key.Questions.First().Id, Points = 5, UpdatedAt = DateTime.UtcNow });
        context.ProjectGradeImports.Add(new ProjectGradeImport { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = students[0].Id, ProjectScore = 80, SourceFileName = "proje.xlsx", RowNumber = 2, ImportedAt = DateTime.UtcNow });
        context.QuestionCancellationSuggestions.Add(new QuestionCancellationSuggestion { Id = Guid.NewGuid(), ExamId = examId, SourceBookletCode = "A", SourceQuestionNumber = 1, TargetBookletCode = "B", TargetQuestionNumber = 2, CreatedAt = DateTime.UtcNow });
        context.ImportValidationIssues.Add(new ImportValidationIssue { Id = Guid.NewGuid(), ExamImportId = import.Id, Source = "classList", RowNumber = 2, Message = "Sentetik uyarı" });
        context.GradeAdjustments.Add(new GradeAdjustment { Id = Guid.NewGuid(), ExamResultId = results[0].Id, UserId = userId, Type = GradeAdjustmentType.ManualOverride, Amount = 5, PreviousScore = 50, NewScore = 55, Reason = "Sentetik gerekçe", CreatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();
        var outcome = await host.Service<ILearningOutcomeService>().CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
        var mappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2] }] };
        await host.Service<ILearningOutcomeService>().SaveOutcomeMappingsAsync(examId, mappings, default);
        context.ChangeTracker.Clear();
    }

    private static async Task<Dictionary<string, int>> CountsAsync(AuditScenarioHost host)
    {
        var context = host.Context;
        return new Dictionary<string, int>
        {
            ["Exams"] = await context.Exams.CountAsync(),
            ["ExamImports"] = await context.ExamImports.CountAsync(),
            ["ImportedStudents"] = await context.ImportedStudents.CountAsync(),
            ["OpticalExamRecords"] = await context.OpticalExamRecords.CountAsync(),
            ["ImportValidationIssues"] = await context.ImportValidationIssues.CountAsync(),
            ["ExamAnswerKeys"] = await context.ExamAnswerKeys.CountAsync(),
            ["ExamAnswerKeyVersions"] = await context.ExamAnswerKeyVersions.CountAsync(),
            ["ExamBooklets"] = await context.ExamBooklets.CountAsync(),
            ["ExamQuestions"] = await context.ExamQuestions.CountAsync(),
            ["BookletQuestions"] = await context.BookletQuestions.CountAsync(),
            ["BookletQuestionMappings"] = await context.BookletQuestionMappings.CountAsync(),
            ["StudentMatches"] = await context.StudentMatches.CountAsync(),
            ["ExamResults"] = await context.ExamResults.CountAsync(),
            ["GradeAdjustments"] = await context.GradeAdjustments.CountAsync(),
            ["StudentQuestionScores"] = await context.StudentQuestionScores.CountAsync(),
            ["ProjectGradeImports"] = await context.ProjectGradeImports.CountAsync(),
            ["QuestionLearningOutcomes"] = await context.QuestionLearningOutcomes.CountAsync(),
            ["QuestionCancellationSuggestions"] = await context.QuestionCancellationSuggestions.CountAsync()
        };
    }
}
