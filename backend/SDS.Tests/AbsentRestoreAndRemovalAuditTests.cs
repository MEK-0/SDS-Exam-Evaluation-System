// T6-02: yanlışlıkla devamsız işaretlenen karma sınav öğrencisinin optik puanını ve silinen notların denetim kaydını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AnswerKeys;
using SDS.Application.Audit;
using SDS.Application.Exams;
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

public sealed class AbsentRestoreAndRemovalAuditTests
{
    private const string Reason = "Yanlış devamsız işaretlenmiş";
    private const string Present = "100001";
    private const string WronglyAbsent = "100002";
    private const string TrulyAbsent = "100003";

    [Fact]
    public async Task H21_GradingAbsentStudentRestoresOpticalScore()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await CompletedMixedExamAsync(setup);
        var openEnded = OpenEnded(setup);
        var sheet = await openEnded.GetQuestionScoresAsync(examId, default);
        Assert.True(Row(sheet!, WronglyAbsent).CanRestoreOpticalScore);
        Assert.False(Row(sheet!, TrulyAbsent).CanRestoreOpticalScore);

        var saved = await openEnded.SaveQuestionScoresAsync(examId, Scores(sheet!, WronglyAbsent), default);

        var row = Row(saved!, WronglyAbsent);
        Assert.Equal(GradeStatus.Graded, row.Status);
        Assert.Equal(45m, row.OpticalScore);
        Assert.Equal(70m, row.RawScore);
        Assert.False(row.CanRestoreOpticalScore);
        var studentId = row.ImportedStudentId;
        var result = await setup.Context.ExamResults.AsNoTracking().SingleAsync(item => item.ImportedStudentId == studentId);
        Assert.Equal(70m, result.FinalizedScore);
        Assert.Equal(25m, result.ManualScore);
        var match = await setup.Context.StudentMatches.AsNoTracking().SingleAsync(item => item.ImportedStudentId == studentId);
        Assert.Equal(StudentMatchStatus.Matched, match.Status);
        Assert.NotNull(match.OpticalExamRecordId);
        var analysis = await setup.Analysis.GetAsync(examId, studentId, default);
        Assert.Equal(45m, analysis!.SelectedStudent!.OpticalScore);
        Assert.Equal(3, analysis.SelectedStudent.CorrectCount);
        Assert.True(await setup.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.MatchCreated && item.TargetId == match.Id));
    }

    [Fact]
    public async Task H21_NoOpticalRecordKeepsZero()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await CompletedMixedExamAsync(setup);
        var openEnded = OpenEnded(setup);
        var sheet = await openEnded.GetQuestionScoresAsync(examId, default);

        var saved = await openEnded.SaveQuestionScoresAsync(examId, Scores(sheet!, TrulyAbsent), default);

        var row = Row(saved!, TrulyAbsent);
        Assert.Equal(0m, row.OpticalScore);
        Assert.Equal(25m, row.RawScore);
    }

    [Fact]
    public async Task H22_AuditListsRemovedGrades()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.AddOpenEndedExamAsync();
        setup.Context.ExamImports.RemoveRange(setup.Context.ExamImports.Where(item => item.ExamId == examId));
        await setup.Context.SaveChangesAsync();
        var openEnded = OpenEnded(setup);
        await openEnded.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        await UploadAsync(setup, examId, false, Present, WronglyAbsent, TrulyAbsent);
        foreach (var (number, score) in new[] { (Present, 72.5m), (WronglyAbsent, 80m) })
        {
            var studentId = await setup.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId && item.StudentNumber == number).Select(item => item.Id).SingleAsync();
            await openEnded.SaveGradeAsync(examId, studentId, new OpenEndedGradeRequest { RawScore = score, Reason = Reason }, default);
        }

        await UploadAsync(setup, examId, true, TrulyAbsent);

        var entry = await setup.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.GradedStudentsRemoved);
        Assert.Equal($"GradedStudents=2;{Present}=72.5;{WronglyAbsent}=80", entry.OldValue);
        var query = new AuditQueryService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), setup.Grades, new AuditLog(setup.Context, setup.Dean));
        var page = await query.GetAsync(new AuditEntryQuery { Action = AuditActions.GradedStudentsRemoved }, default);
        Assert.Equal(entry.OldValue, Assert.Single(page.Items).OldValue);
        var outsider = new FixedUser(Guid.NewGuid(), UserRole.Instructor);
        var forbidden = new AuditQueryService(setup.Context, outsider, new AccessPolicy(setup.Context, outsider), setup.Grades, new AuditLog(setup.Context, outsider));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => forbidden.GetAsync(new AuditEntryQuery(), default));
    }

    private static OpenEndedService OpenEnded(TermPolicyFixture setup)
    {
        return new OpenEndedService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), setup.Grades, new AuditLog(setup.Context, setup.Dean));
    }

    private static StudentDataImportService Imports(TermPolicyFixture setup)
    {
        return new StudentDataImportService(setup.Context, new AccessPolicy(setup.Context, setup.Dean), new OpticalFileParser(), new ClassListParser(), new AuditLog(setup.Context, setup.Dean));
    }

    private static async Task UploadAsync(TermPolicyFixture setup, Guid examId, bool confirm, params string[] numbers)
    {
        await using var classList = Workbook(numbers);
        await Imports(setup).ImportClassListAsync(examId, [new ClassListFileInput(classList, "sinif.xlsx")], default, confirm);
    }

    private static MemoryStream Workbook(string[] numbers)
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Sayfa");
            sheet.Cell(1, 1).Value = "OGRENCINO";
            sheet.Cell(1, 2).Value = "ADSOYAD";
            for (var index = 0; index < numbers.Length; index++)
            {
                sheet.Cell(index + 2, 1).Value = numbers[index];
                sheet.Cell(index + 2, 2).Value = "Kurgu Öğrenci";
            }
            workbook.SaveAs(stream);
        }
        stream.Position = 0;
        return stream;
    }

    private static async Task<Guid> CompletedMixedExamAsync(TermPolicyFixture setup)
    {
        var access = new AccessPolicy(setup.Context, setup.Dean);
        var versionId = TestOpticalTemplates.AddVersion(setup.Context, studentNumberLength: 6, bookletTypeStart: 6, answersStart: 7, answersLength: 4);
        await setup.Context.SaveChangesAsync();
        var templateId = await setup.Context.OpticalTemplateVersions.Where(item => item.Id == versionId).Select(item => item.OpticalTemplateId).SingleAsync();
        var exam = await new ExamService(setup.Context, access).CreateExamAsync(setup.CourseId, new CreateExamRequest { ExamType = ExamType.Midterm, EvaluationType = EvaluationType.Mixed, OpticalTemplateId = templateId }, default);
        var examId = exam!.Id;
        await using var optical = new MemoryStream(Encoding.UTF8.GetBytes($"{Present}AAAAA\n{WronglyAbsent}AAAAB\n"));
        await using var classList = Workbook([Present, WronglyAbsent, TrulyAbsent]);
        await Imports(setup).ImportAsync(examId, optical, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default);
        var key = ScoringFixture.KeyRequest(100, 4, ("A", "AAAA"));
        key.ManualQuestions = [new ManualQuestionRequest { Points = 20 }, new ManualQuestionRequest { Points = 20 }];
        await setup.AnswerKeys.UpdateAsync(examId, key, default);
        var matching = new StudentMatchingService(setup.Context, setup.Dean, access, new AuditLog(setup.Context, setup.Dean));
        var ignoredId = await setup.Context.OpticalExamRecords.Where(item => item.ExamImport.ExamId == examId && item.StudentNumber == WronglyAbsent).Select(item => item.Id).SingleAsync();
        await matching.IgnoreOpticalAsync(examId, new IgnoreOpticalRequest { OpticalExamRecordId = ignoredId }, default);
        await matching.RunAsync(examId, default);
        await matching.AcceptAbsentSuggestionsAsync(examId, default);
        var wronglyAbsentId = await setup.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId && item.StudentNumber == WronglyAbsent).Select(item => item.Id).SingleAsync();
        await matching.MarkAbsentAsync(examId, new MarkAbsentRequest { ImportedStudentId = wronglyAbsentId }, default);
        await matching.ConfirmAsync(examId, default);
        await setup.Grades.CalculateAsync(examId, default);
        var openEnded = OpenEnded(setup);
        var sheet = await openEnded.GetQuestionScoresAsync(examId, default);
        await openEnded.SaveQuestionScoresAsync(examId, Scores(sheet!, Present), default);
        var outcome = await setup.Outcomes.CreateOutcomeAsync(setup.CourseId, new CreateLearningOutcomeRequest { Description = "Karma çıktı" }, default);
        await setup.Outcomes.CompleteExamAsync(examId, new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } }, default);
        return examId;
    }

    private static StudentScoreRowResponse Row(QuestionScoreSheetResponse sheet, string number) => sheet.Students.Single(item => item.StudentNumber == number);

    private static SaveQuestionScoresRequest Scores(QuestionScoreSheetResponse sheet, string number)
    {
        var numbers = sheet.Questions.Select(item => item.QuestionNumber).ToList();
        return new SaveQuestionScoresRequest
        {
            Reason = Reason,
            Students = [new StudentQuestionScoresInput { ImportedStudentId = Row(sheet, number).ImportedStudentId, Scores = [new QuestionScoreInput { QuestionNumber = numbers[0], Points = 10 }, new QuestionScoreInput { QuestionNumber = numbers[1], Points = 15 }] }]
        };
    }
}
