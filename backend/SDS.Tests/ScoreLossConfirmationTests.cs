// Eski kayıtta ilk nota dönüşü, puan silen ve elle verilmiş notu ezen işlemlerin onay korumasını sınar.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.Imports;
using SDS.Application.LearningOutcomes;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ScoreLossConfirmationTests
{
    private const string Number = "10000001";
    private const string Reason = "Sınav kâğıdı kontrol edildi";

    [Fact]
    public async Task K7_CorrectedUnscaledRecordCanReturnToFirstScore()
    {
        await using var exam = await Sheet.CreateAsync(null, 100);
        await exam.AddUnscaledResultAsync(85, 95);
        await exam.MarkCompletedAsync();

        await exam.GradeAsync(85);

        var result = await exam.ResultAsync();
        Assert.Equal(85m, result.AdjustedScore);
        var adjustment = Assert.Single(result.Adjustments);
        Assert.Equal(95m, adjustment.PreviousScore);
        Assert.Equal(85m, adjustment.NewScore);
    }

    [Fact]
    public async Task Y2_20_MarkingAbsentWithQuestionScoresRequiresConfirmation()
    {
        await using var exam = await Sheet.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(15, 25);

        var exception = await Assert.ThrowsAsync<ScoreRemovalConfirmationRequiredException>(() => exam.AbsentAsync(false));

        Assert.Equal(2, exception.Details.QuestionScoreCount);
        Assert.StartsWith("2 soru puanı silinecek", exception.Message);
        Assert.Equal(2, await exam.Context.StudentQuestionScores.AsNoTracking().CountAsync());
        Assert.Equal(GradeStatus.Graded, (await exam.ResultAsync()).Status);
    }

    [Fact]
    public async Task Y2_20_ConfirmedAbsentRemovesScoresAndAuditsThem()
    {
        await using var exam = await Sheet.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(15, 25);

        await exam.AbsentAsync(true);

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync());
        var result = await exam.ResultAsync();
        Assert.Equal(GradeStatus.Absent, result.Status);
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.TargetId == result.Id && item.OldValue == "80 (S1=15; S2=25)" && item.NewValue == "Absent"));
    }

    [Fact]
    public async Task Y2_20_CompletedCorrectionOverHandGivenScoreRequiresConfirmation()
    {
        await using var exam = await Sheet.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(15, 25);
        await exam.CompleteAsync();
        await exam.OverrideAsync(95);

        var exception = await Assert.ThrowsAsync<OverrideReplacementConfirmationRequiredException>(() => exam.ScoreAsync(10, 25, false));

        Assert.Equal(1, exception.Details.OverriddenStudentCount);
        Assert.Equal(95m, (await exam.ResultAsync()).AdjustedScore);
        Assert.Equal(15m, await exam.FirstQuestionScoreAsync());

        await exam.ScoreAsync(10, 25, true);

        Assert.Equal(70m, (await exam.ResultAsync()).AdjustedScore);
        Assert.Equal(10m, await exam.FirstQuestionScoreAsync());
    }

    [Fact]
    public async Task Y2_20_CompletedCorrectionAfterScoreCorrectionNeedsNoConfirmation()
    {
        await using var exam = await Sheet.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(15, 25);
        await exam.CompleteAsync();

        await exam.ScoreAsync(10, 25, false);
        await exam.ScoreAsync(20, 25, false);

        Assert.Equal(90m, (await exam.ResultAsync()).AdjustedScore);
    }

    private sealed class Sheet(TermPolicyFixture setup) : IAsyncDisposable
    {
        public SdsDbContext Context => setup.Context;
        private Guid Id { get; set; }
        private OpenEndedService OpenEnded => new(Context, setup.Dean, new AccessPolicy(Context, setup.Dean), setup.Grades, new AuditLog(Context, setup.Dean));

        public static async Task<Sheet> CreateAsync(decimal[]? points, decimal maximumScore)
        {
            var fixture = await TermPolicyFixture.CreateAsync();
            var exam = new Sheet(fixture) { Id = await fixture.AddOpenEndedExamAsync() };
            exam.Context.ExamImports.RemoveRange(exam.Context.ExamImports.Where(item => item.ExamId == exam.Id));
            await exam.Context.SaveChangesAsync();
            await exam.UploadAsync();
            await exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = maximumScore, QuestionPoints = points?.ToList() }, default);
            return exam;
        }

        public async Task GradeAsync(decimal score)
        {
            await OpenEnded.SaveGradeAsync(Id, await StudentIdAsync(), new OpenEndedGradeRequest { RawScore = score, Reason = Reason }, default);
        }

        public async Task AbsentAsync(bool confirm)
        {
            await OpenEnded.SaveGradeAsync(Id, await StudentIdAsync(), new OpenEndedGradeRequest { IsAbsent = true, Reason = Reason, ConfirmScoreRemoval = confirm }, default);
        }

        public async Task ScoreAsync(int first, int second, bool confirm = false)
        {
            var scores = new[] { first, second }.Select((points, index) => new QuestionScoreInput { QuestionNumber = index + 1, Points = points }).ToList();
            var request = new SaveQuestionScoresRequest
            {
                Reason = Reason,
                ConfirmOverrideReplacement = confirm,
                Students = [new StudentQuestionScoresInput { ImportedStudentId = await StudentIdAsync(), Scores = scores }]
            };
            await OpenEnded.SaveQuestionScoresAsync(Id, request, default);
        }

        public async Task OverrideAsync(decimal score)
        {
            await setup.Grades.UpdateAsync(Id, await StudentIdAsync(), new UpdateGradeRequest { AdjustedScore = score, Reason = Reason }, default);
        }

        public async Task AddUnscaledResultAsync(decimal rawScore, decimal adjustedScore)
        {
            Context.ExamResults.Add(new ExamResult { Id = Guid.NewGuid(), ExamId = Id, ImportedStudentId = await StudentIdAsync(), RawScore = rawScore, AdjustedScore = adjustedScore, Status = GradeStatus.Graded, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await Context.SaveChangesAsync();
        }

        public async Task MarkCompletedAsync()
        {
            var stored = await Context.Exams.SingleAsync(item => item.Id == Id);
            stored.Status = ExamStatus.Completed;
            await Context.SaveChangesAsync();
        }

        public async Task CompleteAsync()
        {
            var outcome = await setup.Outcomes.CreateOutcomeAsync(setup.CourseId, new CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default);
            var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } };
            await setup.Outcomes.CompleteExamAsync(Id, request, default);
        }

        public async Task<ExamResult> ResultAsync()
        {
            var studentId = await StudentIdAsync();
            return await Context.ExamResults.AsNoTracking().Include(item => item.Adjustments).SingleAsync(item => item.ImportedStudentId == studentId);
        }

        public Task<decimal> FirstQuestionScoreAsync()
        {
            return Context.StudentQuestionScores.AsNoTracking()
                .Where(item => item.ExamId == Id && item.ExamQuestion.CanonicalQuestionNumber == 1)
                .Select(item => item.Points)
                .SingleAsync();
        }

        public ValueTask DisposeAsync() => setup.DisposeAsync();

        private Task<Guid> StudentIdAsync()
        {
            return Context.ImportedStudents.Where(item => item.ExamImport.ExamId == Id && item.StudentNumber == Number).Select(item => item.Id).SingleAsync();
        }

        private async Task UploadAsync()
        {
            var imports = new StudentDataImportService(Context, new AccessPolicy(Context, setup.Dean), new OpticalFileParser(), new ClassListParser(), new AuditLog(Context, setup.Dean));
            using var classList = new MemoryStream();
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.AddWorksheet("Sayfa");
                sheet.Cell(1, 1).Value = "OGRENCINO";
                sheet.Cell(1, 2).Value = "ADSOYAD";
                sheet.Cell(2, 1).Value = Number;
                sheet.Cell(2, 2).Value = "Kurgu Öğrenci";
                workbook.SaveAs(classList);
            }
            classList.Position = 0;
            await imports.ImportClassListAsync(Id, [new ClassListFileInput(classList, "sinif.xlsx")], default, false);
        }
    }
}
