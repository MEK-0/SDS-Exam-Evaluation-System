// T5a-02: açık uçlu sınavda soru başı azami puanı, soru puanı girişini, toplu yüklemeyi ve analize yansımasını sınar.
using System;
using System.Collections.Generic;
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
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class QuestionScoreTests
{
    private const string One = "10000001";
    private const string Two = "10000002";
    private const string Reason = "Sınav kâğıdı okundu";

    [Fact]
    public async Task Y2_20_QuestionMaximumsMustTotalMaximumScore()
    {
        await using var exam = await Scored.CreateAsync(null, 100);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => exam.SettingsAsync(100, [40m, 50m]));
        await Assert.ThrowsAsync<ArgumentException>(() => exam.SettingsAsync(100, [100m, 0m]));
        await Assert.ThrowsAsync<ArgumentException>(() => exam.SettingsAsync(100, [33.333m, 66.667m]));

        Assert.Contains("eşit olmalıdır", exception.Message);
        Assert.False(await exam.Context.ExamAnswerKeys.AnyAsync(item => item.ExamId == exam.Id));
    }

    [Fact]
    public async Task Y2_20_EqualDistributionKeepsExactTotal()
    {
        await using var exam = await Scored.CreateAsync(null, 100);

        var response = await exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100, DistributeEqually = true }, default);

        Assert.Equal([33.33m, 33.33m, 33.34m], response!.QuestionPoints!);
        var questions = await exam.Context.ExamQuestions.AsNoTracking().Where(item => item.ExamAnswerKey.ExamId == exam.Id).ToListAsync();
        Assert.All(questions, item => Assert.Equal(QuestionScoreSource.Manual, item.Source));
    }

    [Fact]
    public async Task Y2_20_RawScoreIsSumOfQuestionScores()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);

        await exam.ScoreAsync(One, 15, 25);

        var result = await exam.ResultAsync(One);
        Assert.Equal(40m, result.RawScore);
        Assert.Equal(80m, result.ScaledScore);
        Assert.Equal(80m, result.AdjustedScore);
        Assert.Equal(GradeStatus.Graded, result.Status);
    }

    [Fact]
    public async Task Y2_20_ScoreAboveQuestionMaximumRejected()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);

        await Assert.ThrowsAsync<ArgumentException>(() => exam.ScoreAsync(One, 21, 10));
        await Assert.ThrowsAsync<ArgumentException>(() => exam.ScoreAsync(One, -1, 10));

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync());
        Assert.False(await exam.Context.ExamResults.AnyAsync(item => item.ExamId == exam.Id));
    }

    [Fact]
    public async Task Y2_20_MissingQuestionShowsIncompleteAndBlocksCompletion()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 15, null);
        await exam.ScoreAsync(Two, 20, 30);

        var sheet = await exam.OpenEnded.GetQuestionScoresAsync(exam.Id, default);

        var row = sheet!.Students.Single(item => item.StudentNumber == One);
        Assert.Equal(GradeStatus.Incomplete, row.Status);
        Assert.Equal(15m, row.EnteredTotal);
        Assert.Null(row.RawScore);
        Assert.Null(row.AdjustedScore);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.CompleteAsync());
        Assert.Contains("1 öğrencinin soru puanları eksik", exception.Message);

        await exam.AbsentAsync(One);
        await exam.CompleteAsync();

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync(item => item.ImportedStudent.StudentNumber == One));
    }

    [Fact]
    public async Task Y2_20_TotalEntryRejectedWhenQuestionPointsDefined()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => await exam.OpenEnded.SaveGradeAsync(exam.Id, await exam.StudentIdAsync(One), new OpenEndedGradeRequest { RawScore = 40, Reason = Reason }, default));

        Assert.Contains("soru soru", exception.Message);
    }

    [Fact]
    public async Task Y2_20_ExamWithoutQuestionPointsKeepsTotalEntry()
    {
        await using var exam = await Scored.CreateAsync(null, 50);
        await exam.SettingsAsync(50, null);

        await exam.OpenEnded.SaveGradeAsync(exam.Id, await exam.StudentIdAsync(One), new OpenEndedGradeRequest { RawScore = 40, Reason = Reason }, default);

        Assert.Equal(80m, (await exam.ResultAsync(One)).AdjustedScore);
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.OpenEnded.GetQuestionScoresAsync(exam.Id, default));
    }

    [Fact]
    public async Task Y2_20_BulkImportReportsInvalidCells()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await using var content = Workbook(["Öğrenci No", "S1", "S2"], [One, "25", "12,5"], [Two, "20", "yok"], ["99999999", "1", "1"]);

        var response = await exam.OpenEnded.ImportGradesAsync(exam.Id, content, "puanlar.xlsx", default);

        Assert.Equal(2, response!.ImportedCount);
        Assert.Contains(response.Issues, item => item.StartsWith("2. satır, S1:", StringComparison.Ordinal));
        Assert.Contains(response.Issues, item => item.StartsWith("3. satır, S2:", StringComparison.Ordinal));
        Assert.Contains(response.Issues, item => item.StartsWith("4. satır:", StringComparison.Ordinal));
        var sheet = await exam.OpenEnded.GetQuestionScoresAsync(exam.Id, default);
        Assert.Equal([null, 12.5m], sheet!.Students.Single(item => item.StudentNumber == One).Scores.Select(item => item.Points));
        Assert.Equal([20m, null], sheet.Students.Single(item => item.StudentNumber == Two).Scores.Select(item => item.Points));
        Assert.All(sheet.Students, item => Assert.Equal(GradeStatus.Incomplete, item.Status));
    }

    [Fact]
    public async Task Y2_20_TemplateRoundTripsThroughImport()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 10, 20);

        var bytes = await exam.OpenEnded.GetQuestionScoreTemplateAsync(exam.Id, default);

        using var workbook = new XLWorkbook(new MemoryStream(bytes!));
        var sheet = workbook.Worksheets.First();
        Assert.Equal(["Öğrenci No", "S1", "S2"], new[] { 1, 2, 3 }.Select(column => sheet.Cell(1, column).GetString()));
        Assert.Equal(One, sheet.Cell(2, 1).GetString());
        sheet.Cell(3, 2).Value = 5;
        sheet.Cell(3, 3).Value = 6;
        var filled = new MemoryStream();
        workbook.SaveAs(filled);
        filled.Position = 0;

        var response = await exam.OpenEnded.ImportGradesAsync(exam.Id, filled, "puanlar.xlsx", default);

        Assert.Empty(response!.Issues);
        Assert.Equal(30m, (await exam.ResultAsync(One)).RawScore);
        Assert.Equal(11m, (await exam.ResultAsync(Two)).RawScore);
    }

    [Fact]
    public async Task Y2_20_BulkImportRejectedOnCompletedExam()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 20, 30);
        await exam.ScoreAsync(Two, 10, 10);
        await exam.CompleteAsync();
        await using var content = Workbook(["Öğrenci No", "S1", "S2"], [One, "1", "1"]);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.OpenEnded.ImportGradesAsync(exam.Id, content, "puanlar.xlsx", default));

        Assert.Contains("Tamamlanmış", exception.Message);
        Assert.Equal(50m, (await exam.ResultAsync(One)).RawScore);
    }

    [Fact]
    public async Task Y2_20_CompletedCorrectionRequiresReason()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 15, 25);
        await exam.AbsentAsync(Two);
        await exam.CompleteAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => exam.ScoreAsync(One, 20, 25, " "));
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.ScoreAsync(One, null, 25));
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.ScoreAsync(Two, 10, null));

        await exam.ScoreAsync(One, 20, 25);
        await exam.ScoreAsync(Two, 10, 15);

        var corrected = await exam.ResultAsync(One);
        Assert.Equal(45m, corrected.RawScore);
        Assert.Equal(90m, corrected.FinalizedScore);
        var adjustment = Assert.Single(corrected.Adjustments);
        Assert.Equal(80m, adjustment.PreviousScore);
        Assert.Equal(90m, adjustment.NewScore);
        Assert.Equal(Reason, adjustment.Reason);
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.TargetId == corrected.Id && item.OldValue == "80 (S1=15)" && item.NewValue == "90 (S1=20)"));
        var wasAbsent = await exam.ResultAsync(Two);
        Assert.Equal(GradeStatus.Graded, wasAbsent.Status);
        Assert.Equal(50m, wasAbsent.FinalizedScore);
    }

    [Fact]
    public async Task Y2_20_UnchangedScoresWriteNothingAndKeepBonus()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 15, 25);
        await exam.Setup.Grades.AddBonusAsync(exam.Id, new BonusRequest { ImportedStudentIds = [await exam.StudentIdAsync(One)], Amount = 5, IdempotencyKey = "soru-bonus", Reason = Reason }, default);
        var audits = await exam.Context.AuditEntries.CountAsync();

        await exam.ScoreAsync(One, 15, 25);

        Assert.Equal(audits, await exam.Context.AuditEntries.CountAsync());
        Assert.Equal(85m, (await exam.ResultAsync(One)).AdjustedScore);

        await exam.ScoreAsync(One, 20, 25);

        Assert.Equal(95m, (await exam.ResultAsync(One)).AdjustedScore);
    }

    [Fact]
    public async Task Y2_20_OutcomeSuccessUsesPartialCredit()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 20, 15);
        await exam.ScoreAsync(Two, 10, 30);
        await exam.CompleteAsync(1, 2);
        var analysisService = exam.Setup.Analysis;

        var analysis = await analysisService.GetAsync(exam.Id, null, default);

        var questions = analysis!.Questions.OrderBy(item => item.QuestionNumber).ToList();
        Assert.Equal([75m, 75m], questions.Select(item => item.SuccessRate));
        Assert.Equal([1, 1], questions.Select(item => item.CorrectCount));
        Assert.Equal([2, 2], questions.Select(item => item.ParticipatingCount));
        Assert.Equal([20m, 30m], questions.Select(item => item.MaximumPoints!.Value));
        Assert.Equal([15m, 22.5m], questions.Select(item => item.AverageScore!.Value));
        var outcome = Assert.Single(analysis.LearningOutcomes);
        Assert.Equal(75m, outcome.SuccessRate);
        Assert.Equal(50m, outcome.DistributedPoints);

        using var workbook = new XLWorkbook(new MemoryStream((await analysisService.ExportAsync(exam.Id, default))!));
        Assert.Equal(0.75, workbook.Worksheet("Soru Analizi").Cell(2, 2).GetDouble());
        Assert.Equal(20, workbook.Worksheet("Soru Analizi").Cell(2, 5).GetDouble());
        Assert.Equal(0.75, workbook.Worksheet("Öğrenme Çıktıları").Cell(2, 4).GetDouble());
        Assert.Equal(50, workbook.Worksheet("Öğrenme Çıktıları").Cell(2, 5).GetDouble());
    }

    [Fact]
    public async Task Y2_20_ChangingQuestionPointsRequiresConfirmation()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 15, 25);
        await exam.ScoreAsync(Two, 5, null);

        var exception = await Assert.ThrowsAsync<ScoreResetConfirmationRequiredException>(() => exam.SettingsAsync(50, [25m, 25m]));

        Assert.Equal(2, exception.Details.EnteredStudentCount);
        Assert.Equal(3, await exam.Context.StudentQuestionScores.CountAsync());
        Assert.Equal(2, await exam.Context.ExamResults.CountAsync(item => item.ExamId == exam.Id));
        await exam.SettingsAsync(50, [20m, 30m]);
        Assert.Equal(3, await exam.Context.StudentQuestionScores.CountAsync());

        await exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 50, QuestionPoints = [25m, 25m], ConfirmScoreReset = true }, default);

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync());
        Assert.False(await exam.Context.ExamResults.AnyAsync(item => item.ExamId == exam.Id));
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.OpenEndedSettingsSaved && item.NewValue!.Contains("ClearedStudents=2")));
    }

    [Fact]
    public async Task K40_ReuploadKeepsQuestionScoresAndConfirmsRemoval()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        await exam.ScoreAsync(One, 15, null);

        await exam.UploadAsync(false, One);

        Assert.Equal(15m, (await exam.Context.StudentQuestionScores.AsNoTracking().SingleAsync()).Points);

        var exception = await Assert.ThrowsAsync<GradeRemovalConfirmationRequiredException>(() => exam.UploadAsync(false, Two));
        Assert.Equal(1, exception.Details.GradedStudentCount);
        Assert.Equal(1, await exam.Context.StudentQuestionScores.CountAsync());

        await exam.UploadAsync(true, Two);

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync());
    }

    [Fact]
    public async Task Y2_20_UnrelatedInstructorCannotReadOrWriteQuestionScores()
    {
        await using var exam = await Scored.CreateAsync([20m, 30m], 50);
        var outsider = new FixedUser(Guid.NewGuid(), UserRole.Instructor);
        var access = new AccessPolicy(exam.Context, outsider);
        var service = new OpenEndedService(exam.Context, outsider, access, exam.Setup.Grades, new AuditLog(exam.Context, outsider));

        Assert.Null(await service.GetQuestionScoresAsync(exam.Id, default));
        Assert.Null(await service.GetQuestionScoreTemplateAsync(exam.Id, default));
        Assert.Null(await service.SaveQuestionScoresAsync(exam.Id, new SaveQuestionScoresRequest { Reason = Reason }, default));
    }

    private static MemoryStream Workbook(string[] headers, params string[][] rows)
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Sayfa");
            var all = new[] { headers }.Concat(rows).ToList();
            for (var row = 0; row < all.Count; row++)
            {
                for (var column = 0; column < all[row].Length; column++) sheet.Cell(row + 1, column + 1).Value = all[row][column];
            }
            workbook.SaveAs(stream);
        }
        stream.Position = 0;
        return stream;
    }

    private sealed class Scored(TermPolicyFixture setup) : IAsyncDisposable
    {
        public TermPolicyFixture Setup { get; } = setup;
        public SDS.Infrastructure.Persistence.SdsDbContext Context => Setup.Context;
        public Guid Id { get; private set; }
        public OpenEndedService OpenEnded => new(Context, Setup.Dean, new AccessPolicy(Context, Setup.Dean), Setup.Grades, new AuditLog(Context, Setup.Dean));

        public static async Task<Scored> CreateAsync(decimal[]? points, decimal maximumScore)
        {
            var exam = new Scored(await TermPolicyFixture.CreateAsync());
            exam.Id = await exam.Setup.AddOpenEndedExamAsync();
            exam.Context.ExamImports.RemoveRange(exam.Context.ExamImports.Where(item => item.ExamId == exam.Id));
            await exam.Context.SaveChangesAsync();
            await exam.UploadAsync(false, One, Two);
            if (points is not null) await exam.SettingsAsync(maximumScore, points);
            return exam;
        }

        public async Task UploadAsync(bool confirm, params string[] numbers)
        {
            var imports = new StudentDataImportService(Context, new AccessPolicy(Context, Setup.Dean), new OpticalFileParser(), new ClassListParser(), new AuditLog(Context, Setup.Dean));
            await using var classList = Workbook(["OGRENCINO", "ADSOYAD"], numbers.Select(number => new[] { number, "Kurgu Öğrenci" }).ToArray());
            await imports.ImportClassListAsync(Id, [new ClassListFileInput(classList, "sinif.xlsx")], default, confirm);
        }

        public Task SettingsAsync(decimal maximumScore, decimal[]? points)
        {
            return OpenEnded.SaveSettingsAsync(Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = maximumScore, QuestionPoints = points?.ToList() }, default);
        }

        public Task<Guid> StudentIdAsync(string number)
        {
            return Context.ImportedStudents.Where(item => item.ExamImport.ExamId == Id && item.StudentNumber == number).Select(item => item.Id).SingleAsync();
        }

        public async Task ScoreAsync(string number, int? first, int? second, string reason = Reason)
        {
            var request = new SaveQuestionScoresRequest
            {
                Reason = reason,
                Students = [new StudentQuestionScoresInput { ImportedStudentId = await StudentIdAsync(number), Scores = [new QuestionScoreInput { QuestionNumber = 1, Points = first }, new QuestionScoreInput { QuestionNumber = 2, Points = second }] }]
            };
            await OpenEnded.SaveQuestionScoresAsync(Id, request, default);
        }

        public async Task AbsentAsync(string number)
        {
            await OpenEnded.SaveGradeAsync(Id, await StudentIdAsync(number), new OpenEndedGradeRequest { IsAbsent = true, Reason = Reason, ConfirmScoreRemoval = true }, default);
        }

        public async Task<ExamResult> ResultAsync(string number)
        {
            var studentId = await StudentIdAsync(number);
            return await Context.ExamResults.AsNoTracking().Include(item => item.Adjustments).SingleAsync(item => item.ImportedStudentId == studentId);
        }

        public async Task CompleteAsync(params int[] questionNumbers)
        {
            var existing = await Setup.Outcomes.GetCourseOutcomesAsync(Setup.CourseId, default);
            var outcomeId = existing!.Count > 0 ? existing.First().Id : (await Setup.Outcomes.CreateOutcomeAsync(Setup.CourseId, new CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default))!.Id;
            List<int> numbers = questionNumbers.Length == 0 ? [1] : questionNumbers.ToList();
            var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcomeId, QuestionNumbers = numbers }] } };
            await Setup.Outcomes.CompleteExamAsync(Id, request, default);
        }

        public ValueTask DisposeAsync() => Setup.DisposeAsync();
    }
}
