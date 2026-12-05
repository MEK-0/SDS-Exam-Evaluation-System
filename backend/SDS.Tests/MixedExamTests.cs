// T5a-03: karma sınavda optik ve açık uçlu bölümlerin puanlanmasını, kesinleşmesini, analizini ve veri korumasını sınar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AnswerKeys;
using SDS.Application.Grades;
using SDS.Application.Imports;
using SDS.Application.LearningOutcomes;
using SDS.Application.Matching;
using SDS.Application.OpenEnded;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class MixedExamTests
{
    private const string One = "10000001";
    private const string Two = "10000002";
    private const string Three = "10000003";
    private const string Reason = "Sınav kâğıdı okundu";

    [Fact]
    public async Task K24_TotalIsOpticalPlusManual()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        await exam.ScoreAsync(Two, 20, 20);

        var result = await exam.ResultAsync(One);

        Assert.Equal(75m, result.RawScore);
        Assert.Equal(75m, result.ScaledScore);
        Assert.Equal(75m, result.AdjustedScore);
        Assert.Equal(30m, result.ManualScore);
        Assert.Equal(GradeStatus.Graded, result.Status);

        await exam.CompleteAsync();

        var frozen = await exam.ResultAsync(One);
        Assert.Equal(75m, frozen.FinalizedScore);
        Assert.NotNull(frozen.FinalizedLetterGrade);
        Assert.Equal(GradeStatus.Absent, (await exam.ResultAsync(Three)).Status);
    }

    [Fact]
    public async Task K24_ManualQuestionsAreOutsideBooklets()
    {
        await using var exam = await Mixed.CreateReadyAsync();

        var key = await exam.Setup.AnswerKeys.GetAsync(exam.Id, default);

        Assert.True(key!.IsComplete);
        Assert.Equal(4, key.QuestionCount);
        Assert.Equal(100m, key.MaximumScore);
        Assert.Equal(60m, key.Questions.Sum(item => item.Points));
        Assert.All(key.Booklets, booklet => Assert.Equal(4, booklet.Questions.Count));
        Assert.Equal([5, 6], key.ManualQuestions!.Select(item => item.QuestionNumber));
        var manual = await exam.Context.ExamQuestions.AsNoTracking().Where(item => item.Source == QuestionScoreSource.Manual).Include(item => item.BookletQuestions).ToListAsync();
        Assert.Equal(2, manual.Count);
        Assert.All(manual, item => Assert.Empty(item.BookletQuestions));
    }

    [Fact]
    public async Task K24_SectionsMustFitMaximumScore()
    {
        await using var exam = await Mixed.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => exam.SaveKeyAsync(Mixed.Key([60m, 40m])));
        var explicitPoints = Mixed.Key([20m, 20m]);
        foreach (var question in explicitPoints.Questions) question.Points = 20;
        await Assert.ThrowsAsync<ArgumentException>(() => exam.SaveKeyAsync(explicitPoints));
        var withoutManual = await exam.SaveKeyAsync(Mixed.Key([]));

        Assert.False(withoutManual!.IsComplete);
    }

    [Fact]
    public async Task K24_RecalculationKeepsManualScores()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        var cancelled = Mixed.Key([20m, 20m]);
        cancelled.Booklets[0].Questions[3].Status = ExamQuestionStatus.Cancelled;
        cancelled.Booklets[0].Questions[3].CancellationPolicy = QuestionCancellationPolicy.DeductAndScale;

        await exam.SaveKeyAsync(cancelled);
        await exam.Setup.Grades.CalculateAsync(exam.Id, default);

        var result = await exam.ResultAsync(One);
        Assert.Equal(90m, result.RawScore);
        Assert.Equal(30m, result.ManualScore);
        Assert.Equal(2, await exam.Context.StudentQuestionScores.CountAsync());
    }

    [Fact]
    public async Task K24_CannotCompleteWithMissingManualScores()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        await exam.ScoreAsync(Two, 20, null);

        var incomplete = await exam.ResultAsync(Two);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.CompleteAsync());

        Assert.Equal(GradeStatus.Incomplete, incomplete.Status);
        Assert.Null(incomplete.RawScore);
        Assert.Contains("1 öğrencinin açık uçlu puanları eksik", exception.Message);
    }

    [Fact]
    public async Task K42_DeletingScoresResolvesStudentWithoutOpticalRecord()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        await exam.ScoreAsync(Two, 20, 20);
        await exam.ScoreAsync(Three, 10, null);

        var grades = await exam.Setup.Grades.GetAsync(exam.Id, default);
        var sheet = await exam.OpenEnded.GetQuestionScoresAsync(exam.Id, default);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.CompleteAsync());

        Assert.Equal([await exam.StudentIdAsync(Three)], grades!.ManualScoreConflictStudentIds!);
        Assert.Equal(1, sheet!.ConflictCount);
        var row = sheet.Students.Single(item => item.StudentNumber == Three);
        Assert.True(row.HasConflict);
        Assert.False(row.HasOpticalRecord);
        Assert.Contains("optikte kayıtlı değil", exception.Message);
        Assert.Equal(GradeStatus.Absent, (await exam.ResultAsync(Three)).Status);

        await exam.ScoreAsync(Three, null, null);
        await exam.CompleteAsync();

        Assert.Equal(GradeStatus.Absent, (await exam.ResultAsync(Three)).Status);
    }

    [Fact]
    public async Task K42_FixingMatchingResolvesStudentWithoutOpticalRecord()
    {
        await using var exam = await Mixed.CreateAsync();
        await exam.ImportAsync(false, [One, Two, Three], (One, "AAAB"), ("99999999", "AAAA"));
        await exam.SaveKeyAsync(Mixed.Key([20m, 20m]));
        await exam.Matching.RunAsync(exam.Id, default);
        var stray = await exam.Context.OpticalExamRecords.AsNoTracking().SingleAsync(item => item.StudentNumber == "99999999");
        await exam.Matching.IgnoreOpticalAsync(exam.Id, new IgnoreOpticalRequest { OpticalExamRecordId = stray.Id }, default);
        await exam.Matching.MarkAbsentAsync(exam.Id, new MarkAbsentRequest { ImportedStudentId = await exam.StudentIdAsync(Two) }, default);
        await exam.Matching.MarkAbsentAsync(exam.Id, new MarkAbsentRequest { ImportedStudentId = await exam.StudentIdAsync(Three) }, default);
        await exam.Matching.ConfirmAsync(exam.Id, default);
        await exam.ScoreAsync(One, 15, 15);
        await exam.ScoreAsync(Two, 20, 20);
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.CompleteAsync());

        await exam.Matching.CreateManualAsync(exam.Id, new ManualMatchRequest { ImportedStudentId = await exam.StudentIdAsync(Two), OpticalExamRecordId = stray.Id }, default);
        await exam.Matching.ConfirmAsync(exam.Id, default);
        var stale = await Assert.ThrowsAsync<InvalidOperationException>(() => exam.CompleteAsync());
        Assert.Contains("yeniden hesaplayın", stale.Message);
        await exam.Setup.Grades.CalculateAsync(exam.Id, default);
        await exam.CompleteAsync();

        Assert.Equal(100m, (await exam.ResultAsync(Two)).FinalizedScore);
    }

    [Fact]
    public async Task K24_AnswerKeyResaveKeepsManualScoresAndOutcomeLinks()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        var outcomeId = await exam.OutcomeIdAsync();
        await exam.Setup.Outcomes.SaveOutcomeMappingsAsync(exam.Id, new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcomeId, QuestionNumbers = [1, 5] }] }, default);
        var withoutManualList = Mixed.Key([20m, 20m], "AAAAA");
        withoutManualList.ManualQuestions = null;

        var response = await exam.SaveKeyAsync(withoutManualList);

        Assert.Equal([6, 7], response!.ManualQuestions!.Select(item => item.QuestionNumber));
        Assert.Equal([15m, 15m], await exam.Context.StudentQuestionScores.AsNoTracking().OrderBy(item => item.ExamQuestion.CanonicalQuestionNumber).Select(item => item.Points).ToListAsync());
        var linked = await exam.Context.QuestionLearningOutcomes.AsNoTracking().Select(item => item.ExamQuestion.CanonicalQuestionNumber).OrderBy(item => item).ToListAsync();
        Assert.Equal([1, 6], linked);
    }

    [Fact]
    public async Task K24_ChangingManualQuestionsRequiresConfirmation()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        var changed = Mixed.Key([30m, 10m]);

        var exception = await Assert.ThrowsAsync<ScoreResetConfirmationRequiredException>(() => exam.SaveKeyAsync(changed));

        Assert.Equal(1, exception.Details.EnteredStudentCount);
        Assert.Equal(2, await exam.Context.StudentQuestionScores.CountAsync());
        Assert.Equal(75m, (await exam.ResultAsync(One)).AdjustedScore);

        changed.ConfirmScoreReset = true;
        await exam.SaveKeyAsync(changed);

        Assert.False(await exam.Context.StudentQuestionScores.AnyAsync());
        var result = await exam.ResultAsync(One);
        Assert.Equal(GradeStatus.NotEntered, result.Status);
        Assert.Null(result.AdjustedScore);
        Assert.Equal(0m, result.ManualScore);
    }

    [Fact]
    public async Task K24_AnalysisCombinesBothSections()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 20, 10);
        await exam.ScoreAsync(Two, 10, 20);
        await exam.CompleteAsync(1, 5);

        var analysis = await exam.Setup.Analysis.GetAsync(exam.Id, await exam.StudentIdAsync(One), default);

        Assert.Equal("Karma", analysis!.General.ExamFormat);
        Assert.Equal(6, analysis.General.QuestionCount);
        Assert.Equal([1, 2, 3, 4, 5, 6], analysis.Questions.Select(item => item.QuestionNumber).OrderBy(item => item));
        var manual = analysis.Questions.Single(item => item.QuestionNumber == 5);
        Assert.Equal(75m, manual.SuccessRate);
        Assert.Equal(20m, manual.MaximumPoints);
        var outcome = Assert.Single(analysis.LearningOutcomes);
        Assert.Equal(35m, outcome.DistributedPoints);
        Assert.NotNull(outcome.SuccessRate);
        Assert.Equal(decimal.Round((100m * 15 + 75m * 20) / 35, 4), decimal.Round(outcome.SuccessRate!.Value, 4));
        var detail = analysis.SelectedStudent!;
        Assert.Equal(4, detail.Questions.Count);
        Assert.Equal([20m, 10m], detail.ManualQuestions!.Select(item => item.Points!.Value));
        Assert.Equal(45m, detail.OpticalScore);
        Assert.Equal(30m, detail.ManualScore);
    }

    [Fact]
    public async Task Y5_8_OpenEndedScoreDistribution()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 20, 0);
        await exam.ScoreAsync(Two, 10, 15);
        await exam.CompleteAsync(1, 5);

        var analysis = await exam.Setup.Analysis.GetAsync(exam.Id, null, default);

        Assert.Equal([5, 6], analysis!.OpenEndedDistributions!.Select(item => item.QuestionNumber));
        var first = analysis.OpenEndedDistributions!.First();
        Assert.Equal(15m, first.AverageScore);
        Assert.Equal([0, 0, 1, 0, 0, 1], first.Bands.Select(item => item.Count));
        var second = analysis.OpenEndedDistributions!.Last();
        Assert.Equal([1, 0, 0, 1, 0, 0], second.Bands.Select(item => item.Count));
        Assert.Equal(4, analysis.Questions.Count(item => item.MaximumPoints is null));
        var manual = analysis.Questions.Single(item => item.QuestionNumber == 5);
        Assert.Equal(0.75m, manual.Difficulty);
        Assert.Null(manual.WrongCount);
        Assert.Equal("Yetersiz veri", manual.DiscriminationNote);
        Assert.All(analysis.Choices, item => Assert.True(item.QuestionNumber <= 4));
    }

    [Fact]
    public async Task K24_ManualQuestionsExcludedFromChoiceDistribution()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 20, 10);
        await exam.ScoreAsync(Two, 10, 20);
        await exam.CompleteAsync();

        var analysis = await exam.Setup.Analysis.GetAsync(exam.Id, null, default);

        Assert.Equal([1, 2, 3, 4], analysis!.Choices.Select(item => item.QuestionNumber).OrderBy(item => item));
        var page = await exam.Setup.Outcomes.GetExamPageAsync(exam.Id, default);
        Assert.True(page!.IsMultipleChoice);
        Assert.Equal(6, page.QuestionCount);
        Assert.Equal(4, page.OpticalQuestionCount);
    }

    [Fact]
    public async Task K24_CompletedCorrectionKeepsOpticalPartAndAbsentCanBeGraded()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);
        await exam.ScoreAsync(Two, 20, 20);
        await exam.CompleteAsync();

        await exam.ScoreAsync(One, 20, 15);
        await exam.ScoreAsync(Three, 10, 15);

        var corrected = await exam.ResultAsync(One);
        Assert.Equal(80m, corrected.RawScore);
        Assert.Equal(80m, corrected.FinalizedScore);
        Assert.Equal(35m, corrected.ManualScore);
        Assert.Equal(75m, Assert.Single(corrected.Adjustments).PreviousScore);
        var wasAbsent = await exam.ResultAsync(Three);
        Assert.Equal(GradeStatus.Graded, wasAbsent.Status);
        Assert.Equal(25m, wasAbsent.FinalizedScore);
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.ScoreAsync(One, null, 15));
    }

    [Fact]
    public async Task K40_MixedReuploadKeepsManualScores()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        await exam.ScoreAsync(One, 15, 15);

        await exam.ImportAsync(false, [One, Two, Three], (One, "AAAA"), (Two, "AAAA"));

        Assert.Equal(2, await exam.Context.StudentQuestionScores.CountAsync());
        Assert.Equal(GradeStatus.NotEntered, (await exam.ResultAsync(One)).Status);
        await exam.ConfirmMatchingAsync();
        await exam.Setup.Grades.CalculateAsync(exam.Id, default);
        Assert.Equal(90m, (await exam.ResultAsync(One)).RawScore);

        var exception = await Assert.ThrowsAsync<GradeRemovalConfirmationRequiredException>(() => exam.ImportAsync(false, [Two], (Two, "AAAA")));

        Assert.Equal(1, exception.Details.GradedStudentCount);
        Assert.Equal(2, await exam.Context.StudentQuestionScores.CountAsync());
    }

    [Fact]
    public async Task K23_MixedBookletMappingCoversOnlyOpticalQuestions()
    {
        await using var exam = await Mixed.CreateAsync();
        var request = Mixed.Key([20m, 20m]);
        request.Booklets.Add(new AnswerKeyBookletRequest { BookletCode = "B", Questions = Enumerable.Range(1, 4).Select(number => new BookletQuestionRequest { ExamQuestionNumber = number, DisplayQuestionNumber = number, AcceptedAnswers = ["A"] }).ToList() });
        await exam.SaveKeyAsync(request);

        var page = await exam.Setup.Outcomes.ApplyReverseMappingAsync(exam.Id, new ReverseBookletMappingRequest { BookletCode = "B" }, default);

        var mapping = Assert.Single(page!.BookletMappings);
        Assert.Equal([4, 3, 2, 1], mapping.Items.Select(item => item.BookletQuestionNumber));
    }

    [Fact]
    public async Task K24_TemplateAndBulkImportUseManualQuestionNumbers()
    {
        await using var exam = await Mixed.CreateReadyAsync();

        var bytes = await exam.OpenEnded.GetQuestionScoreTemplateAsync(exam.Id, default);
        using var workbook = new XLWorkbook(new MemoryStream(bytes!));
        var sheet = workbook.Worksheets.First();
        Assert.Equal(["Öğrenci No", "S5", "S6"], new[] { 1, 2, 3 }.Select(column => sheet.Cell(1, column).GetString()));
        sheet.Cell(2, 2).Value = 15;
        sheet.Cell(2, 3).Value = 15;
        var filled = new MemoryStream();
        workbook.SaveAs(filled);
        filled.Position = 0;

        var response = await exam.OpenEnded.ImportGradesAsync(exam.Id, filled, "puanlar.xlsx", default);

        Assert.Equal(1, response!.ImportedCount);
        Assert.Empty(response.Issues);
        Assert.Equal(75m, (await exam.ResultAsync(One)).RawScore);
    }

    [Fact]
    public async Task K24_TotalEntryAndSettingsStayOpenEndedOnly()
    {
        await using var exam = await Mixed.CreateReadyAsync();
        var studentId = await exam.StudentIdAsync(One);

        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.OpenEnded.SaveGradeAsync(exam.Id, studentId, new OpenEndedGradeRequest { RawScore = 10, Reason = Reason }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => exam.OpenEnded.SaveSettingsAsync(exam.Id, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default));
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

    private sealed class Mixed(TermPolicyFixture setup) : IAsyncDisposable
    {
        public TermPolicyFixture Setup { get; } = setup;
        public SDS.Infrastructure.Persistence.SdsDbContext Context => Setup.Context;
        public Guid Id { get; private set; }
        private AccessPolicy Access => new(Context, Setup.Dean);
        private AuditLog Audit => new(Context, Setup.Dean);
        public OpenEndedService OpenEnded => new(Context, Setup.Dean, Access, Setup.Grades, Audit);
        public StudentMatchingService Matching => new(Context, Setup.Dean, Access, Audit);

        public static async Task<Mixed> CreateAsync()
        {
            var exam = new Mixed(await TermPolicyFixture.CreateAsync());
            var versionId = TestOpticalTemplates.AddVersion(exam.Context, studentNumberLength: 8, bookletTypeStart: 8, answersStart: 9, answersLength: 4);
            await exam.Context.SaveChangesAsync();
            var templateId = await exam.Context.OpticalTemplateVersions.Where(item => item.Id == versionId).Select(item => item.OpticalTemplateId).SingleAsync();
            var created = await new ExamService(exam.Context, exam.Access).CreateExamAsync(exam.Setup.CourseId, new SDS.Application.Exams.CreateExamRequest { ExamType = ExamType.Midterm, EvaluationType = EvaluationType.Mixed, OpticalTemplateId = templateId }, default);
            exam.Id = created!.Id;
            return exam;
        }

        public static async Task<Mixed> CreateReadyAsync()
        {
            var exam = await CreateAsync();
            await exam.ImportAsync(false, [One, Two, Three], (One, "AAAB"), (Two, "AAAA"));
            await exam.SaveKeyAsync(Key([20m, 20m]));
            await exam.ConfirmMatchingAsync();
            await exam.Setup.Grades.CalculateAsync(exam.Id, default);
            return exam;
        }

        public static UpdateAnswerKeyRequest Key(decimal[] manual, string answers = "AAAA")
        {
            var request = ScoringFixture.KeyRequest(100, answers.Length, ("A", answers));
            request.ManualQuestions = manual.Select(points => new ManualQuestionRequest { Points = points }).ToList();
            return request;
        }

        public Task<AnswerKeyResponse?> SaveKeyAsync(UpdateAnswerKeyRequest request) => Setup.AnswerKeys.UpdateAsync(Id, request, default);

        public async Task ImportAsync(bool confirm, string[] classNumbers, params (string Number, string Answers)[] optical)
        {
            var imports = new StudentDataImportService(Context, Access, new OpticalFileParser(), new ClassListParser(), Audit);
            var text = string.Concat(optical.Select(row => $"{row.Number}A{row.Answers}\n"));
            await using var opticalStream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            await using var classList = Workbook(["OGRENCINO", "ADSOYAD"], classNumbers.Select(number => new[] { number, "Kurgu Öğrenci" }).ToArray());
            await imports.ImportAsync(Id, opticalStream, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default, confirm);
        }

        public async Task ConfirmMatchingAsync()
        {
            await Matching.RunAsync(Id, default);
            await Matching.AcceptAbsentSuggestionsAsync(Id, default);
            await Matching.ConfirmAsync(Id, default);
        }

        public Task<Guid> StudentIdAsync(string number)
        {
            return Context.ImportedStudents.Where(item => item.ExamImport.ExamId == Id && item.StudentNumber == number).Select(item => item.Id).SingleAsync();
        }

        public async Task ScoreAsync(string number, int? first, int? second)
        {
            var key = await Setup.AnswerKeys.GetAsync(Id, default);
            var numbers = key!.ManualQuestions!.Select(item => item.QuestionNumber).ToList();
            var request = new SaveQuestionScoresRequest
            {
                Reason = Reason,
                Students = [new StudentQuestionScoresInput { ImportedStudentId = await StudentIdAsync(number), Scores = [new QuestionScoreInput { QuestionNumber = numbers[0], Points = first }, new QuestionScoreInput { QuestionNumber = numbers[1], Points = second }] }]
            };
            await OpenEnded.SaveQuestionScoresAsync(Id, request, default);
        }

        public async Task<ExamResult> ResultAsync(string number)
        {
            var studentId = await StudentIdAsync(number);
            return await Context.ExamResults.AsNoTracking().Include(item => item.Adjustments).SingleAsync(item => item.ImportedStudentId == studentId);
        }

        public async Task<Guid> OutcomeIdAsync()
        {
            return (await Setup.Outcomes.CreateOutcomeAsync(Setup.CourseId, new CreateLearningOutcomeRequest { Description = "Karma çıktı" }, default))!.Id;
        }

        public async Task CompleteAsync(params int[] questionNumbers)
        {
            var existing = await Setup.Outcomes.GetCourseOutcomesAsync(Setup.CourseId, default);
            var outcomeId = existing!.Count > 0 ? existing.First().Id : await OutcomeIdAsync();
            List<int> numbers = questionNumbers.Length == 0 ? [1] : questionNumbers.ToList();
            var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcomeId, QuestionNumbers = numbers }] } };
            await Setup.Outcomes.CompleteExamAsync(Id, request, default);
        }

        public ValueTask DisposeAsync() => Setup.DisposeAsync();
    }
}
