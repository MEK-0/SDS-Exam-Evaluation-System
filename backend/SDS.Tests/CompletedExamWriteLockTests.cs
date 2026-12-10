// T2-06/KK7: tamamlanmış sınavda veri ya da sonuç değiştiren her yazma yolunun 409 verdiğini, tek izinli yolun gerekçeli düzeltme olduğunu sınar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.Audit;
using SDS.Application.Grades;
using SDS.Application.Imports;
using SDS.Application.LearningOutcomes;
using SDS.Application.Matching;
using SDS.Application.OpenEnded;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class CompletedExamWriteLockTests
{
    private static readonly IReadOnlyDictionary<string, Func<LockedExams, Task>> BlockedWrites = new Dictionary<string, Func<LockedExams, Task>>
    {
        ["ExamsController.UploadFiles"] = exams => exams.ImportFilesAsync(),
        ["ExamsController.UploadOpenEndedClassList"] = exams => exams.ImportClassListAsync(),
        ["ExamsController.DeleteExam"] = exams => exams.Exams.DeleteExamAsync(exams.ExamId, default),
        ["ExamsController.RemoveFiles#optical"] = exams => exams.Imports.RemoveAsync(exams.ExamId, "optical", null, default),
        ["ExamsController.RemoveFiles#classList"] = exams => exams.Imports.RemoveAsync(exams.ExamId, "classList", null, default),
        ["ExamsController.UpdateAnswerKey"] = exams => exams.Setup.AnswerKeys.UpdateAsync(exams.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "BB")), default),
        ["ExamsController.UpdateBooklets"] = exams => exams.Setup.AnswerKeys.UpdateAsync(exams.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "CC")), default),
        ["QuestionPapersController.Upload"] = exams => exams.QuestionPapers.UploadAsync(exams.ExamId, new MemoryStream(), "soru.pdf", default),
        ["QuestionPapersController.AiParse"] = exams => exams.QuestionPapersAi.ParseAsync(exams.ExamId, Guid.NewGuid(), default),
        ["QuestionPapersController.Delete"] = exams => exams.QuestionPapers.DeleteAsync(exams.ExamId, Guid.NewGuid(), default),
        ["QuestionPapersController.Approve"] = exams => exams.QuestionPapers.ApproveAsync(exams.ExamId, Guid.NewGuid(), new ApproveQuestionPaperRequest(), default),
        ["BookletMappingSuggestionsController.Suggest"] = exams => exams.BookletSuggestions.SuggestAsync(exams.ExamId, default),
        ["BookletMappingSuggestionsController.Approve"] = exams => exams.BookletSuggestions.ApproveAsync(exams.ExamId, new ApproveBookletSuggestionsRequest { Items = [new ApproveBookletSuggestionItem { BookletCode = "B", ReferenceQuestionNumber = 1, BookletQuestionNumber = 2 }] }, default),
        ["BookletMappingSuggestionsController.Reject"] = exams => exams.BookletSuggestions.RejectAsync(exams.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default),
        ["ExamsController.RunMatching"] = exams => exams.Matching.RunAsync(exams.ExamId, default),
        ["ExamsController.CreateManualMatch"] = exams => exams.Matching.CreateManualAsync(exams.ExamId, new ManualMatchRequest { ImportedStudentId = exams.UnmatchedStudentId, OpticalExamRecordId = exams.FreeRecordId }, default),
        ["ExamsController.MarkAbsent"] = exams => exams.Matching.MarkAbsentAsync(exams.ExamId, new MarkAbsentRequest { ImportedStudentId = exams.UnmatchedStudentId }, default),
        ["ExamsController.IgnoreOptical"] = exams => exams.Matching.IgnoreOpticalAsync(exams.ExamId, new IgnoreOpticalRequest { OpticalExamRecordId = exams.FreeRecordId }, default),
        ["ExamsController.AcceptMatchSuggestion"] = exams => exams.Matching.AcceptSuggestionAsync(exams.ExamId, new AcceptSuggestionRequest { ImportedStudentId = exams.UnmatchedStudentId, OpticalExamRecordId = exams.FreeRecordId }, default),
        ["ExamsController.AcceptAbsentSuggestions"] = exams => exams.Matching.AcceptAbsentSuggestionsAsync(exams.ExamId, default),
        ["ExamsController.RemoveManualMatch"] = exams => exams.Matching.RemoveManualAsync(exams.ExamId, exams.ManualMatchId, default),
        ["ExamsController.ConfirmMatching"] = exams => exams.Matching.ConfirmAsync(exams.ExamId, default),
        ["ExamsController.CalculateGrades"] = exams => exams.Setup.Grades.CalculateAsync(exams.ExamId, default),
        ["ExamsController.ImportProjectGrades"] = exams => exams.ImportProjectGradesAsync(),
        ["ExamsController.SaveBookletMappings"] = exams => exams.Setup.Outcomes.SaveBookletMappingsAsync(exams.ExamId, ReversedMappings(), default),
        ["ExamsController.ApplyReverseBookletMapping"] = exams => exams.Setup.Outcomes.ApplyReverseMappingAsync(exams.ExamId, new ReverseBookletMappingRequest { BookletCode = "B" }, default),
        ["ExamsController.SaveLearningOutcomeMappings"] = exams => exams.Setup.Outcomes.SaveOutcomeMappingsAsync(exams.ExamId, new SaveLearningOutcomeMappingsRequest(), default),
        ["ExamsController.ApproveCancellationSuggestion"] = exams => exams.Suggestions.ApproveAsync(exams.ExamId, exams.SuggestionId, default),
        ["ExamsController.RejectCancellationSuggestion"] = exams => exams.Suggestions.RejectAsync(exams.ExamId, exams.SuggestionId, default),
        ["ExamsController.SaveOpenEndedSettings"] = exams => exams.OpenEnded.SaveSettingsAsync(exams.OpenExamId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default),
        ["ExamsController.ImportOpenEndedGrades"] = exams => exams.ImportOpenEndedGradesAsync(),
        ["ExamsController.SaveOpenEndedGrade#newResult"] = exams => exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentWithoutResultId, new OpenEndedGradeRequest { RawScore = 50, Reason = "Sonradan giriş" }, default),
        ["ExamsController.SaveOpenEndedGrade#absent"] = exams => exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentId, new OpenEndedGradeRequest { IsAbsent = true, Reason = "Durum değişikliği" }, default),
        ["ExamsController.SaveOpenEndedQuestionScores#newResult"] = exams => exams.OpenEnded.SaveQuestionScoresAsync(exams.OpenExamId, new SaveQuestionScoresRequest { Reason = "Sonradan giriş", Students = [new StudentQuestionScoresInput { ImportedStudentId = exams.OpenStudentWithoutResultId, Scores = [new QuestionScoreInput { QuestionNumber = 1, Points = 10 }] }] }, default),
        ["OpticalTemplatesController.BindToExam"] = exams => exams.Templates.BindToExamAsync(exams.ExamId, exams.OtherTemplateId, default)
    };

    private static readonly string[] AllowedOrIdempotent =
    [
        "ExamsController.UpdateGrade",
        "ExamsController.AddBonus",
        "ExamsController.CompleteExam",
        "ExamsController.SaveReportInfo"
    ];

    public static IEnumerable<object[]> BlockedWriteNames() => BlockedWrites.Keys.Select(key => new object[] { key });

    [Theory]
    [MemberData(nameof(BlockedWriteNames))]
    public async Task KK7_Y2_30_CompletedExamWriteIsRejected(string endpoint)
    {
        await using var exams = await LockedExams.CreateAsync();
        var before = await exams.SnapshotAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => BlockedWrites[endpoint](exams));

        Assert.Contains("Tamamlanmış", exception.Message);
        exams.Setup.Context.ChangeTracker.Clear();
        Assert.Equal(before, await exams.SnapshotAsync());
    }

    [Fact]
    public void KK7_Y2_30_EveryExamWriteEndpointIsClassified()
    {
        var actions = AuditCoverage.MutatingActions(AuditCoverage.ProductionControllers())
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any(item => item.Template?.StartsWith("exams/{", StringComparison.Ordinal) == true))
            .Select(AuditCoverage.Key)
            .OrderBy(item => item, StringComparer.Ordinal)
            .ToList();

        var classified = BlockedWrites.Keys.Select(key => key.Split('#')[0]).Concat(AllowedOrIdempotent).Distinct().OrderBy(item => item, StringComparer.Ordinal).ToList();

        Assert.Equal(actions, classified);
    }

    [Fact]
    public async Task KK7_Y2_30_CompleteAgainOnCompletedExamWritesNothing()
    {
        await using var exams = await LockedExams.CreateAsync();
        var before = await exams.SnapshotAsync();

        var response = await exams.Setup.Outcomes.CompleteExamAsync(exams.ExamId, new CompleteExamRequest(), default);

        Assert.True(response!.IsComplete);
        exams.Setup.Context.ChangeTracker.Clear();
        Assert.Equal(before, await exams.SnapshotAsync());
    }

    [Fact]
    public async Task KK7_Y2_30_ReasonedBonusIsAllowedAndRecordedAsAdjustment()
    {
        await using var exams = await LockedExams.CreateAsync();

        await exams.Setup.Grades.AddBonusAsync(exams.ExamId, new BonusRequest { ImportedStudentIds = [exams.MatchedStudentId], Amount = 5, IdempotencyKey = "kk7-bonus", Reason = "Soru hatası telafisi" }, default);

        var result = await exams.Setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == exams.MatchedStudentId);
        Assert.Equal(80m, result.FinalizedScore);
        var adjustment = await exams.Setup.Context.GradeAdjustments.AsNoTracking().SingleAsync(item => item.ExamResultId == result.Id);
        Assert.Equal("Soru hatası telafisi", adjustment.Reason);
    }

    [Fact]
    public async Task KK7_Y2_30_OpenEndedCorrectionAfterCompletionIsRecordedAsGradeAdjustment()
    {
        await using var exams = await LockedExams.CreateAsync();

        await exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentId, new OpenEndedGradeRequest { RawScore = 95, Reason = "Okuma hatası düzeltmesi" }, default);

        var result = await exams.Setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == exams.OpenStudentId);
        Assert.Equal(95m, result.FinalizedScore);
        var adjustment = await exams.Setup.Context.GradeAdjustments.AsNoTracking().SingleAsync(item => item.ExamResultId == result.Id);
        Assert.Equal(GradeAdjustmentType.ManualOverride, adjustment.Type);
        Assert.Equal(85m, adjustment.PreviousScore);
        Assert.Equal(95m, adjustment.NewScore);
        Assert.Equal(10m, adjustment.Amount);
        Assert.Equal("Okuma hatası düzeltmesi", adjustment.Reason);
        Assert.Equal(exams.Setup.UserId, adjustment.UserId);
    }

    [Fact]
    public async Task KK7_Y2_30_OpenEndedCorrectionAfterCompletionKeepsRawScore()
    {
        await using var exams = await LockedExams.CreateAsync();

        await exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentId, new OpenEndedGradeRequest { RawScore = 95, Reason = "Okuma hatası düzeltmesi" }, default);

        exams.Setup.Context.ChangeTracker.Clear();
        var result = await exams.Setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == exams.OpenStudentId);
        Assert.Equal(85m, result.RawScore);
        Assert.Equal(95m, result.AdjustedScore);
        Assert.Equal(95m, result.FinalizedScore);
    }

    [Fact]
    public async Task KK7_Y2_30_ResavingCorrectedOpenEndedGradeWritesNothing()
    {
        await using var exams = await LockedExams.CreateAsync();
        await exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentId, new OpenEndedGradeRequest { RawScore = 95, Reason = "Okuma hatası düzeltmesi" }, default);
        var audits = await exams.Setup.Context.AuditEntries.CountAsync();
        var before = await exams.SnapshotAsync();

        var response = await exams.OpenEnded.SaveGradeAsync(exams.OpenExamId, exams.OpenStudentId, new OpenEndedGradeRequest { RawScore = 95, Reason = "Tekrar kayıt" }, default);

        Assert.NotNull(response);
        exams.Setup.Context.ChangeTracker.Clear();
        Assert.Equal(before, await exams.SnapshotAsync());
        Assert.Equal(audits, await exams.Setup.Context.AuditEntries.CountAsync());
    }

    [Theory]
    [InlineData(AuditActions.MatchCreated)]
    [InlineData(AuditActions.CancellationRejected)]
    public async Task KK7_Y2_30_UndoOfDecisionOnCompletedExamIsRejected(string action)
    {
        await using var exams = await LockedExams.CreateAsync();
        var targetId = action == AuditActions.MatchCreated ? exams.ManualMatchId : exams.SuggestionId;
        if (action == AuditActions.CancellationRejected)
        {
            var suggestion = await exams.Setup.Context.QuestionCancellationSuggestions.SingleAsync(item => item.Id == targetId);
            suggestion.Status = CancellationSuggestionStatus.Rejected;
        }
        var entry = new AuditEntry { Id = Guid.NewGuid(), Action = action, TargetType = "Exam", TargetId = targetId, CourseId = exams.Setup.CourseId, FacultyId = exams.Setup.FacultyId, CreatedAt = DateTime.UtcNow };
        exams.Setup.Context.AuditEntries.Add(entry);
        await exams.Setup.Context.SaveChangesAsync();
        var before = await exams.SnapshotAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exams.AuditQueries.UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Geri alma denemesi" }, default));

        Assert.Contains("Tamamlanmış", exception.Message);
        exams.Setup.Context.ChangeTracker.Clear();
        Assert.Equal(before, await exams.SnapshotAsync());
    }

    [Fact]
    public async Task KK7_Y2_30_OutsiderGetsNotFoundInsteadOfCompletedConflict()
    {
        await using var exams = await LockedExams.CreateAsync();
        var outsider = new FixedUser(Guid.NewGuid(), UserRole.Instructor);
        var context = exams.Setup.Context;
        var access = new AccessPolicy(context, outsider);
        var audit = new AuditLog(context, outsider);
        var grades = new GradeService(context, outsider, access, audit);
        var matching = new StudentMatchingService(context, outsider, access, audit);
        var imports = new StudentDataImportService(context, access, new OpticalFileParser(), new ClassListParser(), audit);

        Assert.Null(await matching.RunAsync(exams.ExamId, default));
        Assert.Null(await matching.ConfirmAsync(exams.ExamId, default));
        Assert.Null(await imports.RemoveAsync(exams.ExamId, "optical", null, default));
        Assert.Null(await grades.ImportProjectGradesAsync(exams.ExamId, new MemoryStream(), "proje.xlsx", default));
        Assert.Null(await new LearningOutcomeService(context, access, audit).SaveBookletMappingsAsync(exams.ExamId, ReversedMappings(), default));
        Assert.Null(await new CancellationSuggestionService(context, outsider, access, grades, audit).RejectAsync(exams.ExamId, exams.SuggestionId, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => imports.ImportClassListAsync(exams.OpenExamId, [], default));
    }

    private static SaveBookletQuestionMappingsRequest ReversedMappings()
    {
        return new SaveBookletQuestionMappingsRequest
        {
            Mappings =
            [
                new BookletMappingInput
                {
                    ReferenceBookletCode = "A",
                    BookletCode = "B",
                    Items =
                    [
                        new BookletQuestionMappingItem(1, 2),
                        new BookletQuestionMappingItem(2, 1)
                    ]
                }
            ]
        };
    }

    private sealed class LockedExams : IAsyncDisposable
    {
        private LockedExams(TermPolicyFixture setup)
        {
            Setup = setup;
        }

        public TermPolicyFixture Setup { get; }
        public Guid ExamId { get; private set; }
        public Guid OpenExamId { get; private set; }
        public Guid MatchedStudentId { get; private set; }
        public Guid UnmatchedStudentId { get; private set; }
        public Guid FreeRecordId { get; private set; }
        public Guid ManualMatchId { get; private set; }
        public Guid SuggestionId { get; private set; }
        public Guid OpenStudentId { get; private set; }
        public Guid OpenStudentWithoutResultId { get; private set; }
        public Guid OtherTemplateId { get; private set; }

        private AccessPolicy Access => new(Setup.Context, Setup.Dean);
        private AuditLog Audit => new(Setup.Context, Setup.Dean);
        public ExamService Exams => new(Setup.Context, Access, Audit);
        public StudentDataImportService Imports => new(Setup.Context, Access, new OpticalFileParser(), new ClassListParser(), Audit);
        public StudentMatchingService Matching => new(Setup.Context, Setup.Dean, Access, Audit);
        public QuestionPaperService QuestionPapers => new(Setup.Context, Access, Setup.Dean, new QuestionPaperParser(), Audit);
        public QuestionPaperAiService QuestionPapersAi => new(Setup.Context, Access, Setup.Dean, new FakeAiClient(), new AiQuestionPaperParser(new FakeAiClient()), Audit);
        public BookletMappingSuggestionService BookletSuggestions => new(Setup.Context, Access, new FakeAiClient(), Setup.Outcomes, Audit);
        public CancellationSuggestionService Suggestions => new(Setup.Context, Setup.Dean, Access, Setup.Grades, Audit);
        public OpenEndedService OpenEnded => new(Setup.Context, Setup.Dean, Access, Setup.Grades, Audit);
        public OpticalTemplateService Templates => new(Setup.Context, Setup.Dean, Access, Audit);
        public AuditQueryService AuditQueries => new(Setup.Context, Setup.Dean, Access, Setup.Grades, Audit);

        public static async Task<LockedExams> CreateAsync()
        {
            var exams = new LockedExams(await TermPolicyFixture.CreateAsync());
            await exams.SeedMultipleChoiceAsync();
            await exams.SeedOpenEndedAsync();
            exams.Setup.Context.ChangeTracker.Clear();
            return exams;
        }

        private async Task SeedMultipleChoiceAsync()
        {
            var context = Setup.Context;
            ExamId = await Setup.CompleteExamAsync(Setup.CourseId, ExamType.Midterm, ("100000001", 75m), ("100000002", 50m));
            var import = await context.ExamImports.SingleAsync(item => item.ExamId == ExamId);
            var students = await context.ImportedStudents.Where(item => item.ExamImportId == import.Id).OrderBy(item => item.StudentNumber).ToListAsync();
            MatchedStudentId = students[0].Id;
            UnmatchedStudentId = students[1].Id;
            var matched = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, LineNumber = 1, StudentNumber = "100000001", BookletType = "A", Answers = "AA", IsValid = true };
            var free = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, LineNumber = 2, StudentNumber = "999999999", BookletType = "A", Answers = "AB", IsValid = true };
            FreeRecordId = free.Id;
            ManualMatchId = Guid.NewGuid();
            SuggestionId = Guid.NewGuid();
            context.AddRange(matched, free);
            context.StudentMatches.Add(new StudentMatch { Id = ManualMatchId, ExamId = ExamId, ImportedStudentId = MatchedStudentId, OpticalExamRecordId = matched.Id, MatchType = StudentMatchType.Manual, Status = StudentMatchStatus.Matched, MatchedAt = DateTime.UtcNow, MatchedByUserId = Setup.UserId });
            var key = await context.ExamAnswerKeys.Include(item => item.Questions).SingleAsync(item => item.ExamId == ExamId);
            var booklet = new ExamBooklet { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, BookletCode = "B", QuestionCount = 2 };
            context.ExamBooklets.Add(booklet);
            context.BookletQuestions.AddRange(key.Questions.Select(question => new BookletQuestion { Id = Guid.NewGuid(), ExamBookletId = booklet.Id, ExamQuestionId = question.Id, DisplayQuestionNumber = question.CanonicalQuestionNumber, AcceptedAnswers = "A" }));
            context.QuestionCancellationSuggestions.Add(new QuestionCancellationSuggestion { Id = SuggestionId, ExamId = ExamId, SourceBookletCode = "A", SourceQuestionNumber = 1, TargetBookletCode = "B", TargetQuestionNumber = 1, Policy = QuestionCancellationPolicy.AwardFullPoints, Status = CancellationSuggestionStatus.Pending, CreatedAt = DateTime.UtcNow });
            var exam = await context.Exams.SingleAsync(item => item.Id == ExamId);
            exam.MatchingCalculated = true;
            exam.MatchingConfirmed = false;
            await context.SaveChangesAsync();
            var templateVersionId = TestOpticalTemplates.AddVersion(context);
            await context.SaveChangesAsync();
            OtherTemplateId = await context.OpticalTemplateVersions.Where(item => item.Id == templateVersionId).Select(item => item.OpticalTemplateId).SingleAsync();
            import.OpticalFileName = "optik.txt";
            await context.SaveChangesAsync();
        }

        private async Task SeedOpenEndedAsync()
        {
            var context = Setup.Context;
            OpenExamId = await Setup.AddOpenEndedExamAsync();
            var import = await context.ExamImports.SingleAsync(item => item.ExamId == OpenExamId);
            OpenStudentId = await context.ImportedStudents.Where(item => item.ExamImportId == import.Id).Select(item => item.Id).SingleAsync();
            await OpenEnded.SaveSettingsAsync(OpenExamId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
            await OpenEnded.SaveGradeAsync(OpenExamId, OpenStudentId, new OpenEndedGradeRequest { RawScore = 85, Reason = "İlk giriş" }, default);
            var later = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "300000002", FirstName = "Öğrenci", LastName = "Sonraki", SourceFileName = "sinif.xlsx", RowNumber = 3 };
            OpenStudentWithoutResultId = later.Id;
            context.ImportedStudents.Add(later);
            var exam = await context.Exams.SingleAsync(item => item.Id == OpenExamId);
            exam.Status = ExamStatus.Completed;
            var result = await context.ExamResults.SingleAsync(item => item.ExamId == OpenExamId);
            result.FinalizedAt = DateTime.UtcNow;
            result.FinalizedScore = 85;
            await context.SaveChangesAsync();
        }

        public async Task ImportFilesAsync()
        {
            await using var optical = new MemoryStream(Encoding.UTF8.GetBytes("100000001 A AA\n"));
            await using var classList = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sinif-listesi-ornek-anonim.xlsx"));
            await Imports.ImportAsync(ExamId, optical, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default);
        }

        public async Task ImportClassListAsync()
        {
            await using var classList = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sinif-listesi-ornek-anonim.xlsx"));
            await Imports.ImportClassListAsync(OpenExamId, [new ClassListFileInput(classList, "sinif.xlsx")], default);
        }

        public async Task ImportProjectGradesAsync()
        {
            using var content = Workbook("PROJENOTU", "100000001", 60);
            await Setup.Grades.ImportProjectGradesAsync(ExamId, content, "proje.xlsx", default);
        }

        public async Task ImportOpenEndedGradesAsync()
        {
            using var content = Workbook("SINAVNOTU", "300000001", 40);
            await OpenEnded.ImportGradesAsync(OpenExamId, content, "notlar.xlsx", default);
        }

        public async Task<string> SnapshotAsync()
        {
            var context = Setup.Context;
            var lines = new List<string>();
            lines.AddRange((await context.Exams.AsNoTracking().ToListAsync()).Select(item => $"exam|{item.Id}|{item.Status}|{item.MatchingCalculated}|{item.MatchingConfirmed}|{item.MatchingUpdatedAt:O}|{item.OpticalTemplateVersionId}"));
            lines.AddRange((await context.ExamImports.AsNoTracking().ToListAsync()).Select(item => $"import|{item.Id}|{item.OpticalFileName}|{item.ClassListFileName}"));
            lines.AddRange((await context.ImportedStudents.AsNoTracking().ToListAsync()).Select(item => $"student|{item.Id}"));
            lines.AddRange((await context.OpticalExamRecords.AsNoTracking().ToListAsync()).Select(item => $"optical|{item.Id}"));
            lines.AddRange((await context.StudentMatches.AsNoTracking().ToListAsync()).Select(item => $"match|{item.Id}|{item.Status}|{item.MatchType}"));
            lines.AddRange((await context.ExamResults.AsNoTracking().ToListAsync()).Select(item => $"result|{item.Id}|{item.Status}|{item.RawScore}|{item.AdjustedScore}|{item.FinalizedScore}"));
            lines.AddRange((await context.GradeAdjustments.AsNoTracking().ToListAsync()).Select(item => $"adjustment|{item.Id}"));
            lines.AddRange((await context.StudentQuestionScores.AsNoTracking().ToListAsync()).Select(item => $"question-score|{item.Id}|{item.Points}"));
            lines.AddRange((await context.ProjectGradeImports.AsNoTracking().ToListAsync()).Select(item => $"project|{item.Id}|{item.ProjectScore}"));
            lines.AddRange((await context.BookletQuestionMappings.AsNoTracking().ToListAsync()).Select(item => $"booklet-map|{item.Id}"));
            lines.AddRange((await context.QuestionLearningOutcomes.AsNoTracking().ToListAsync()).Select(item => $"outcome-map|{item.Id}"));
            lines.AddRange((await context.QuestionCancellationSuggestions.AsNoTracking().ToListAsync()).Select(item => $"suggestion|{item.Id}|{item.Status}"));
            lines.AddRange((await context.BookletQuestions.AsNoTracking().ToListAsync()).Select(item => $"question|{item.Id}|{item.Status}|{item.AcceptedAnswers}"));
            lines.AddRange((await context.ExamAnswerKeys.AsNoTracking().ToListAsync()).Select(item => $"key|{item.Id}|{item.Status}"));
            lines.AddRange((await context.ExamAnswerKeyVersions.AsNoTracking().ToListAsync()).Select(item => $"key-version|{item.Id}"));
            lines.AddRange((await context.AuditEntries.AsNoTracking().ToListAsync()).Select(item => $"audit|{item.Id}"));
            return string.Join('\n', lines.OrderBy(item => item, StringComparer.Ordinal));
        }

        private static MemoryStream Workbook(string scoreHeader, string number, decimal score)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Notlar");
            sheet.Cell(1, 1).Value = "OGRENCINO";
            sheet.Cell(1, 2).Value = scoreHeader;
            sheet.Cell(2, 1).Value = number;
            sheet.Cell(2, 2).Value = score;
            var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;
            return stream;
        }

        public ValueTask DisposeAsync() => Setup.DisposeAsync();
    }
}
