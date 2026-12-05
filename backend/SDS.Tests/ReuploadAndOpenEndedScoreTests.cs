// T5a-01: yeniden yüklemede elle girilen verilerin korunmasını, devamsız düzeltmesini ve açık uçlu puan ölçeklemesini sınar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SDS.Api.Middleware;
using SDS.Application.Admin;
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

public sealed class ReuploadAndOpenEndedScoreTests
{
    private const string One = "10000001";
    private const string Two = "10000002";
    private const string Three = "10000003";
    private const string Four = "10000004";
    private const string Reason = "Sınav kâğıdı kontrol edildi";

    [Fact]
    public async Task H17_ReuploadKeepsManualScoresByStudentNumber()
    {
        await using var exam = await OpenExam.CreateAsync(100);
        await exam.UploadAsync(false, One, Two, Three);
        await exam.GradeAsync(One, 70);
        await exam.BonusAsync(One, 5);
        await exam.AbsentAsync(Two);

        var response = await exam.UploadAsync(false, Three, Two, One, Four);

        Assert.Equal(4, response.StudentCount);
        Assert.Equal(0, response.RemovedGradedStudentCount);
        Assert.Equal(0, response.RemovedUngradedStudentCount);
        var graded = await exam.ResultAsync(One);
        Assert.Equal(70m, graded.RawScore);
        Assert.Equal(75m, graded.AdjustedScore);
        Assert.Equal(GradeStatus.Graded, graded.Status);
        Assert.Equal(5m, graded.Adjustments.Sum(item => item.Amount));
        Assert.Equal(GradeStatus.Absent, (await exam.ResultAsync(Two)).Status);
        Assert.Equal(4, await exam.Context.ImportedStudents.CountAsync(item => item.ExamImport.ExamId == exam.Id));
    }

    [Fact]
    public async Task H17_RemovingGradedStudentRequiresConfirmationAndIsAudited()
    {
        await using var exam = await OpenExam.CreateAsync(100);
        await exam.UploadAsync(false, One, Two, Three);
        await exam.GradeAsync(One, 70);
        await exam.GradeAsync(Two, 80);
        var before = await exam.SnapshotAsync();

        var exception = await Assert.ThrowsAsync<GradeRemovalConfirmationRequiredException>(() => exam.UploadAsync(false, Two, Four));

        Assert.Equal(1, exception.Details.GradedStudentCount);
        Assert.Equal(1, exception.Details.UngradedStudentCount);
        Assert.StartsWith("1 öğrencinin notu var, silinsin mi?", exception.Message);
        Assert.Equal(before, await exam.SnapshotAsync());

        var response = await exam.UploadAsync(true, Two, Four);

        Assert.Equal(1, response.RemovedGradedStudentCount);
        Assert.Equal(1, response.RemovedUngradedStudentCount);
        Assert.Equal(1, await exam.Context.ExamResults.CountAsync(item => item.ExamId == exam.Id));
        Assert.Equal(80m, (await exam.ResultAsync(Two)).AdjustedScore);
        var entry = await exam.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradedStudentsRemoved);
        Assert.Equal($"GradedStudents=1;{One}=70", entry.OldValue);
        Assert.Equal(exam.Id, entry.TargetId);
        Assert.Equal(exam.Setup.CourseId, entry.CourseId);
        Assert.DoesNotContain("Kurgu", $"{entry.OldValue}{entry.NewValue}{entry.Reason}");
    }

    [Fact]
    public async Task H17_RemovingUngradedStudentsNeedsNoConfirmationAndReportsCount()
    {
        await using var exam = await OpenExam.CreateAsync(100);
        await exam.UploadAsync(false, One, Two, Three);
        await exam.GradeAsync(One, 70);

        var response = await exam.UploadAsync(false, One);

        Assert.Equal(2, response.RemovedUngradedStudentCount);
        Assert.Equal(0, response.RemovedGradedStudentCount);
        Assert.False(await exam.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.GradedStudentsRemoved));
    }

    [Fact]
    public async Task H17_RemovingClassListFileWithGradesRequiresConfirmation()
    {
        await using var exam = await OpenExam.CreateAsync(100);
        await exam.UploadAsync(false, One, Two);
        await exam.GradeAsync(One, 70);
        var before = await exam.SnapshotAsync();

        await Assert.ThrowsAsync<GradeRemovalConfirmationRequiredException>(() => exam.Imports.RemoveAsync(exam.Id, "classList", null, default));
        Assert.Equal(before, await exam.SnapshotAsync());

        Assert.True(await exam.Imports.RemoveAsync(exam.Id, "classList", null, default, true));

        Assert.False(await exam.Context.ExamResults.AnyAsync(item => item.ExamId == exam.Id));
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.GradedStudentsRemoved));
    }

    [Fact]
    public async Task H17_UnrelatedInstructorCannotConfirmRemoval()
    {
        await using var exam = await OpenExam.CreateAsync(100);
        await exam.UploadAsync(false, One);
        await exam.GradeAsync(One, 70);
        var before = await exam.SnapshotAsync();
        var outsider = new FixedUser(Guid.NewGuid(), UserRole.Instructor);
        var imports = new StudentDataImportService(exam.Context, new AccessPolicy(exam.Context, outsider), new OpticalFileParser(), new ClassListParser(), new AuditLog(exam.Context, outsider));

        await using var classList = Workbook(["OGRENCINO", "ADSOYAD"], [Two, "Kurgu Öğrenci"]);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => imports.ImportClassListAsync(exam.Id, [new ClassListFileInput(classList, "sinif.xlsx")], default, true));
        Assert.Null(await imports.RemoveAsync(exam.Id, "classList", null, default, true));

        Assert.Equal(before, await exam.SnapshotAsync());
    }

    [Fact]
    public async Task H17_ConfirmationResponseCarriesCounts()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new GradeRemovalConfirmationRequiredException(new GradeRemovalConfirmationResponse(3, 2)),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(409, context.Response.StatusCode);
        Assert.False(body.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(3, body.RootElement.GetProperty("data").GetProperty("gradedStudentCount").GetInt32());
        Assert.Equal(2, body.RootElement.GetProperty("data").GetProperty("ungradedStudentCount").GetInt32());
        Assert.Contains("silinsin mi?", body.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task H17_OpticalReuploadWithResultsSucceeds()
    {
        await using var exam = await OpticalExam.CreateAsync();
        await exam.ImportAsync(false, (One, "AB"), (Two, "AA"), (Three, "BB"));
        await exam.CalculateAsync();
        var grades = exam.Setup.Grades;
        await grades.UpdateAsync(exam.Id, await exam.StudentIdAsync(One), new UpdateGradeRequest { AdjustedScore = 65, Reason = Reason }, default);
        await exam.BonusAsync(Two, 10);

        var response = await exam.ImportAsync(false, (One, "AB"), (Two, "AB"), (Three, "BB"));

        Assert.Equal(0, response.RemovedGradedStudentCount);
        var state = await exam.Context.Exams.AsNoTracking().SingleAsync(item => item.Id == exam.Id);
        Assert.False(state.MatchingCalculated);
        Assert.False(state.MatchingConfirmed);
        Assert.False(await exam.Context.StudentMatches.AnyAsync(item => item.ExamId == exam.Id));
        Assert.Equal(2, await exam.Context.ExamResults.CountAsync(item => item.ExamId == exam.Id));
        var overridden = await exam.ResultAsync(One);
        Assert.Null(overridden.RawScore);
        Assert.Equal(65m, overridden.AdjustedScore);
        Assert.Equal(GradeStatus.NotEntered, overridden.Status);
        var rewarded = await exam.ResultAsync(Two);
        Assert.Null(rewarded.RawScore);
        Assert.Null(rewarded.AdjustedScore);
        Assert.Equal(10m, rewarded.Adjustments.Sum(item => item.Amount));
        Assert.Null((await grades.GetAsync(exam.Id, default))!.CalculatedAt);

        await exam.CalculateAsync();

        Assert.Equal(65m, (await exam.ResultAsync(One)).AdjustedScore);
        Assert.Equal(100m, (await exam.ResultAsync(Two)).RawScore);
        Assert.Equal(100m, (await exam.ResultAsync(Two)).AdjustedScore);
        Assert.Equal(50m, (await exam.ResultAsync(Three)).AdjustedScore);
    }

    [Fact]
    public async Task H17_OpticalReuploadRemovingStudentWithBonusRequiresConfirmation()
    {
        await using var exam = await OpticalExam.CreateAsync();
        await exam.ImportAsync(false, (One, "AB"), (Two, "AA"), (Three, "BB"));
        await exam.CalculateAsync();
        await exam.BonusAsync(Two, 10);
        var before = await exam.SnapshotAsync();

        var exception = await Assert.ThrowsAsync<GradeRemovalConfirmationRequiredException>(() => exam.ImportAsync(false, (One, "AB")));

        Assert.Equal(1, exception.Details.GradedStudentCount);
        Assert.Equal(1, exception.Details.UngradedStudentCount);
        Assert.Equal(before, await exam.SnapshotAsync());

        var response = await exam.ImportAsync(true, (One, "AB"));

        Assert.Equal(1, response.RemovedGradedStudentCount);
        Assert.False(await exam.Context.GradeAdjustments.AnyAsync());
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.GradedStudentsRemoved));
    }

    [Fact]
    public async Task H19_AbsentStudentCanBeGradedWithReason()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One, Two);
        await exam.GradeAsync(One, 40);
        await exam.AbsentAsync(Two);
        await exam.CompleteAsync();
        var frozen = await exam.ResultAsync(Two);
        await exam.Setup.Admin.UpdateGradingPolicyAsync(StricterPolicy(), default);

        await exam.GradeAsync(Two, 46);

        var result = await exam.ResultAsync(Two);
        Assert.Equal(GradeStatus.Graded, result.Status);
        Assert.Equal(46m, result.RawScore);
        Assert.Equal(92m, result.ScaledScore);
        Assert.Equal(92m, result.FinalizedScore);
        Assert.Equal("AA", result.FinalizedLetterGrade);
        Assert.Equal(frozen.GradingPolicyVersionId, result.GradingPolicyVersionId);
        var adjustment = Assert.Single(result.Adjustments);
        Assert.Equal(92m, adjustment.NewScore);
        Assert.Equal(Reason, adjustment.Reason);
        Assert.True(await exam.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.OpenEndedGradeSaved && item.TargetId == result.Id && item.OldValue == "Absent" && item.NewValue == "92"));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.AbsentAsync(Two));
        Assert.Contains("Tamamlanmış", exception.Message);
    }

    [Fact]
    public async Task K7_OpenEndedScoreIsScaledToHundred()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);

        await exam.GradeAsync(One, 40);

        var result = await exam.ResultAsync(One);
        Assert.Equal(40m, result.RawScore);
        Assert.Equal(80m, result.ScaledScore);
        Assert.Equal(80m, result.AdjustedScore);

        await exam.BonusAsync(One, 5);

        Assert.Equal(85m, (await exam.ResultAsync(One)).AdjustedScore);
    }

    [Fact]
    public async Task K7_BulkImportScalesAndKeepsBonus()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One, Two);
        await exam.GradeAsync(One, 30);
        await exam.BonusAsync(One, 5);
        await using var content = Workbook(["OGRENCINO", "SINAVNOTU"], [One, "40"], [Two, "50"]);

        var response = await exam.OpenEnded.ImportGradesAsync(exam.Id, content, "notlar.xlsx", default);

        Assert.Equal(2, response!.ImportedCount);
        var first = await exam.ResultAsync(One);
        Assert.Equal(40m, first.RawScore);
        Assert.Equal(80m, first.ScaledScore);
        Assert.Equal(85m, first.AdjustedScore);
        var second = await exam.ResultAsync(Two);
        Assert.Equal(50m, second.RawScore);
        Assert.Equal(100m, second.AdjustedScore);
    }

    [Fact]
    public async Task K7_ResaveDoesNotEmbedBonus()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);
        await exam.GradeAsync(One, 40);
        await exam.BonusAsync(One, 5);
        var audits = await exam.Context.AuditEntries.CountAsync();

        await exam.GradeAsync(One, 40);

        var result = await exam.ResultAsync(One);
        Assert.Equal(40m, result.RawScore);
        Assert.Equal(85m, result.AdjustedScore);
        Assert.Equal(audits, await exam.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task K7_CompletedCorrectionScalesAndKeepsBonus()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);
        await exam.GradeAsync(One, 40);
        await exam.BonusAsync(One, 5);
        await exam.CompleteAsync();

        await exam.GradeAsync(One, 30);

        var result = await exam.ResultAsync(One);
        Assert.Equal(40m, result.RawScore);
        Assert.Equal(65m, result.AdjustedScore);
        Assert.Equal(65m, result.FinalizedScore);
        var correction = result.Adjustments.Single(item => item.Type == GradeAdjustmentType.ManualOverride);
        Assert.Equal(85m, correction.PreviousScore);
        Assert.Equal(65m, correction.NewScore);
        var before = await exam.SnapshotAsync();

        await exam.GradeAsync(One, 30);

        Assert.Equal(before, await exam.SnapshotAsync());
    }

    [Fact]
    public async Task K7_LegacyDraftIsScaledOnCompletion()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);
        await exam.AddUnscaledResultAsync(One, 40);

        await exam.CompleteAsync();

        var result = await exam.ResultAsync(One);
        Assert.Equal(40m, result.RawScore);
        Assert.Equal(80m, result.ScaledScore);
        Assert.Equal(80m, result.FinalizedScore);
    }

    [Fact]
    public async Task K7_CompletedStoredResultsAreNotRescaled()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);
        await exam.AddUnscaledResultAsync(One, 40);
        var stored = await exam.Context.Exams.SingleAsync(item => item.Id == exam.Id);
        stored.Status = ExamStatus.Completed;
        await exam.Context.SaveChangesAsync();
        var before = await exam.SnapshotAsync();

        await exam.GradeAsync(One, 40);

        Assert.Equal(before, await exam.SnapshotAsync());
    }

    [Fact]
    public async Task H17_SavingUnchangedSettingsKeepsGrades()
    {
        await using var exam = await OpenExam.CreateAsync(50);
        await exam.UploadAsync(false, One);
        await exam.GradeAsync(One, 40);

        await exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 50 }, default);

        Assert.Equal(80m, (await exam.ResultAsync(One)).AdjustedScore);
    }

    private static UpdateGradingPolicyRequest StricterPolicy()
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = 99,
            BaMinimum = 98,
            BbMinimum = 97,
            CbMinimum = 96,
            CcMinimum = 95,
            DcMinimum = 94,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = Reason
        };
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

    private abstract class ExamUnderTest(TermPolicyFixture setup) : IAsyncDisposable
    {
        public TermPolicyFixture Setup { get; } = setup;
        public SDS.Infrastructure.Persistence.SdsDbContext Context => Setup.Context;
        public Guid Id { get; protected set; }
        private AccessPolicy Access => new(Context, Setup.Dean);
        private AuditLog Audit => new(Context, Setup.Dean);
        public StudentDataImportService Imports => new(Context, Access, new OpticalFileParser(), new ClassListParser(), Audit);
        public OpenEndedService OpenEnded => new(Context, Setup.Dean, Access, Setup.Grades, Audit);
        public StudentMatchingService Matching => new(Context, Setup.Dean, Access, Audit);

        public Task<Guid> StudentIdAsync(string number)
        {
            return Context.ImportedStudents.Where(item => item.ExamImport.ExamId == Id && item.StudentNumber == number).Select(item => item.Id).SingleAsync();
        }

        public async Task<ExamResult> ResultAsync(string number)
        {
            var studentId = await StudentIdAsync(number);
            return await Context.ExamResults.AsNoTracking().Include(item => item.Adjustments).SingleAsync(item => item.ImportedStudentId == studentId);
        }

        public async Task BonusAsync(string number, decimal amount)
        {
            var request = new BonusRequest { ImportedStudentIds = [await StudentIdAsync(number)], Amount = amount, IdempotencyKey = Guid.NewGuid().ToString("N"), Reason = Reason };
            await Setup.Grades.AddBonusAsync(Id, request, default);
        }

        public async Task<string> SnapshotAsync()
        {
            var lines = new List<string>();
            lines.AddRange((await Context.Exams.AsNoTracking().ToListAsync()).Select(item => $"exam|{item.Id}|{item.MatchingCalculated}|{item.MatchingConfirmed}|{item.MatchingUpdatedAt:O}"));
            lines.AddRange((await Context.ExamImports.AsNoTracking().ToListAsync()).Select(item => $"import|{item.Id}|{item.ClassListFileName}|{item.OpticalFileName}"));
            lines.AddRange((await Context.ImportedStudents.AsNoTracking().ToListAsync()).Select(item => $"student|{item.Id}|{item.StudentNumber}"));
            lines.AddRange((await Context.OpticalExamRecords.AsNoTracking().ToListAsync()).Select(item => $"optical|{item.Id}"));
            lines.AddRange((await Context.StudentMatches.AsNoTracking().ToListAsync()).Select(item => $"match|{item.Id}"));
            lines.AddRange((await Context.ExamResults.AsNoTracking().ToListAsync()).Select(item => $"result|{item.Id}|{item.Status}|{item.RawScore}|{item.ScaledScore}|{item.AdjustedScore}|{item.FinalizedScore}"));
            lines.AddRange((await Context.GradeAdjustments.AsNoTracking().ToListAsync()).Select(item => $"adjustment|{item.Id}"));
            lines.AddRange((await Context.AuditEntries.AsNoTracking().ToListAsync()).Select(item => $"audit|{item.Id}"));
            return string.Join('\n', lines.OrderBy(item => item, StringComparer.Ordinal));
        }

        public ValueTask DisposeAsync() => Setup.DisposeAsync();
    }

    private sealed class OpenExam(TermPolicyFixture setup) : ExamUnderTest(setup)
    {
        public static async Task<OpenExam> CreateAsync(decimal maximumScore)
        {
            var exam = new OpenExam(await TermPolicyFixture.CreateAsync());
            exam.Id = await exam.Setup.AddOpenEndedExamAsync();
            exam.Context.ExamImports.RemoveRange(exam.Context.ExamImports.Where(item => item.ExamId == exam.Id));
            await exam.Context.SaveChangesAsync();
            await exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = maximumScore }, default);
            return exam;
        }

        public async Task<ImportPreviewResponse> UploadAsync(bool confirm, params string[] numbers)
        {
            await using var classList = Workbook(["OGRENCINO", "ADSOYAD"], numbers.Select(number => new[] { number, "Kurgu Öğrenci" }).ToArray());
            return await Imports.ImportClassListAsync(Id, [new ClassListFileInput(classList, "sinif.xlsx")], default, confirm);
        }

        public async Task GradeAsync(string number, decimal score)
        {
            await OpenEnded.SaveGradeAsync(Id, await StudentIdAsync(number), new OpenEndedGradeRequest { RawScore = score, Reason = Reason }, default);
        }

        public async Task AbsentAsync(string number)
        {
            await OpenEnded.SaveGradeAsync(Id, await StudentIdAsync(number), new OpenEndedGradeRequest { IsAbsent = true, Reason = Reason }, default);
        }

        public async Task AddUnscaledResultAsync(string number, decimal score)
        {
            Context.ExamResults.Add(new ExamResult { Id = Guid.NewGuid(), ExamId = Id, ImportedStudentId = await StudentIdAsync(number), RawScore = score, AdjustedScore = score, Status = GradeStatus.Graded, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await Context.SaveChangesAsync();
        }

        public async Task CompleteAsync()
        {
            var outcome = await Setup.Outcomes.CreateOutcomeAsync(Setup.CourseId, new CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default);
            var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } };
            await Setup.Outcomes.CompleteExamAsync(Id, request, default);
        }
    }

    private sealed class OpticalExam(TermPolicyFixture setup) : ExamUnderTest(setup)
    {
        public static async Task<OpticalExam> CreateAsync()
        {
            var exam = new OpticalExam(await TermPolicyFixture.CreateAsync());
            var versionId = TestOpticalTemplates.AddVersion(exam.Context, studentNumberLength: 8, bookletTypeStart: 8, answersStart: 9, answersLength: 2);
            var entity = new Exam { Id = Guid.NewGuid(), CourseId = exam.Setup.CourseId, OpticalTemplateVersionId = versionId, ExamType = ExamType.Midterm, EvaluationType = EvaluationType.MultipleChoice, CreatedAt = DateTime.UtcNow };
            exam.Context.Exams.Add(entity);
            await exam.Context.SaveChangesAsync();
            exam.Id = entity.Id;
            return exam;
        }

        public async Task<ImportPreviewResponse> ImportAsync(bool confirm, params (string Number, string Answers)[] rows)
        {
            var text = string.Concat(rows.Select(row => $"{row.Number}A{row.Answers}\n"));
            await using var optical = new MemoryStream(Encoding.UTF8.GetBytes(text));
            await using var classList = Workbook(["OGRENCINO", "ADSOYAD"], rows.Select(row => new[] { row.Number, "Kurgu Öğrenci" }).ToArray());
            return await Imports.ImportAsync(Id, optical, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default, confirm);
        }

        public async Task CalculateAsync()
        {
            if (!await Context.ExamAnswerKeys.AnyAsync(item => item.ExamId == Id))
            {
                await Setup.AnswerKeys.UpdateAsync(Id, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default);
            }
            await Matching.RunAsync(Id, default);
            await Matching.ConfirmAsync(Id, default);
            await Setup.Grades.CalculateAsync(Id, default);
        }
    }
}
