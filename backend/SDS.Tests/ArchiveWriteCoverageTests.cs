// H18/KK7: arşiv ve kapalı dönemde not ve sınav yazan her ucun reddedildiğini yansıma ile tarayarak doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Api.Models;
using SDS.Application.ExamCommentary;
using SDS.Application.AiSuggestions;
using SDS.Application.AnswerKeys;
using SDS.Application.AssessmentPlans;
using SDS.Application.Audit;
using SDS.Application.Catalog;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.Matching;
using SDS.Application.OpenEnded;
using SDS.Application.OpticalTemplates;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.ReportSubmissions;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class ArchiveWriteCoverageTests
{
    private const string Reason = "Sentetik istek gerekçesi";

    private delegate Task<Func<Task<ActionResult?>>> Scenario(AuditScenarioHost host);

    private static readonly IReadOnlyDictionary<string, string> NotTermBound = new Dictionary<string, string>
    {
        ["AuthController.Login"] = "Oturum işlemi",
        ["OutcomeSuggestionsController.Suggest"] = "Yapay zekâ önerisi üretir; eşleştirme ya da not yazmaz",
        ["ExamCommentaryController.Draft"] = "Yapay zekâ taslağı üretir; hiçbir şey kaydetmez",
        ["OutcomeSuggestionsController.Accepted"] = "Yalnız kabul sayısını denetim kaydına yazar; not yazmaz",
        ["AuthController.ForgotPassword"] = "Şifre işlemi",
        ["AuthController.ChangePassword"] = "Şifre işlemi",
        ["MeController.SaveTour"] = "Kişisel arayüz tercihi",
        ["AdminController.CreateUser"] = "Kullanıcı yönetimi",
        ["AdminController.UpdateUser"] = "Kullanıcı yönetimi",
        ["AdminController.AssignCourse"] = "Personel ataması; not yazmaz",
        ["AdminController.RemoveCourse"] = "Personel ataması; not yazmaz",
        ["AdminController.ApprovePasswordReset"] = "Şifre işlemi",
        ["AdminController.RejectPasswordReset"] = "Şifre işlemi",
        ["AdminController.UpdateGradingPolicy"] = "Yeni kural sürümü; kapanmış dönemi etkileyen sürümü servis reddeder",
        ["AdminController.UpdateOpticalSettings"] = "Şablon tanımı",
        ["BolognaController.PreviewFromBologna"] = "Katalog önizlemesi",
        ["BolognaController.PreviewFromFile"] = "Katalog önizlemesi",
        ["BolognaController.Apply"] = "Katalog tanımı",
        ["CoordinatorsController.CreateAccounts"] = "Hesap açma",
        ["CoursesController.CreateCourse"] = "Ders açma; servis yalnız açık dönemi kabul eder",
        ["CoursesController.OpenTermCourses"] = "Ders açma; servis yalnız açık dönemi kabul eder",
        ["CoursesController.AssignInstructor"] = "Personel ataması; not yazmaz",
        ["CoursesController.AddAssistant"] = "Personel ataması; not yazmaz",
        ["CoursesController.RemoveAssistant"] = "Personel ataması; not yazmaz",
        ["OpticalTemplatesController.Create"] = "Şablon tanımı",
        ["OpticalTemplatesController.Update"] = "Şablon tanımı",
        ["OpticalTemplatesController.Copy"] = "Şablon tanımı",
        ["OpticalTemplatesController.SetDefault"] = "Şablon tanımı",
        ["OpticalTemplatesController.ClearDefault"] = "Şablon tanımı",
        ["OrganizationController.CreateAcademicYear"] = "Takvim tanımı",
        ["OrganizationController.CreateTerm"] = "Takvim tanımı",
        ["OrganizationController.ChangeTermStatus"] = "Dönem durumunun kendisi",
        ["OrganizationController.CreateDepartment"] = "Bölüm yapısı",
        ["OrganizationController.RenameDepartment"] = "Bölüm yapısı",
        ["OrganizationController.AssignDepartmentHead"] = "Yönetim rolü",
        ["OrganizationController.RemoveDepartmentHead"] = "Yönetim rolü",
        ["OrganizationController.GrantDean"] = "Yönetim rolü",
        ["OrganizationController.RevokeDean"] = "Yönetim rolü",
        ["SystemController.CreateAccount"] = "Hesap yönetimi",
        ["SystemController.ResetPassword"] = "Şifre işlemi",
        ["SystemController.AssignDean"] = "Yönetim rolü",
        ["SystemController.RemoveDean"] = "Yönetim rolü",
        ["SystemController.GrantSystemAdmin"] = "Yönetim rolü",
        ["SystemController.TestAi"] = "Yalnız dış sağlayıcıya bağlantı testi; akademik veri yazmaz"
    };

    private static readonly IReadOnlyDictionary<string, Scenario> TermLocked = new Dictionary<string, Scenario>
    {
        ["ExamsController.CreateExam"] = host => Ready(() => Run(host.Controller<ExamsController>().CreateExam(host.Fixture.CourseId, new CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = host.Fixture.TemplateId }, default))),
        ["ExamsController.CreateLearningOutcome"] = host => Ready(() => Run(host.Controller<ExamsController>().CreateLearningOutcome(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default))),
        ["CatalogController.ChangeOutcomeSet"] = async host =>
        {
            var outcomes = host.Service<ILearningOutcomeService>();
            await outcomes.CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Birinci çıktı" }, default);
            var firstVersionId = await host.Context.Courses.AsNoTracking().Where(item => item.Id == host.Fixture.CourseId).Select(item => item.OutcomeSetVersionId!.Value).SingleAsync();
            await outcomes.CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "İkinci çıktı" }, default);
            return () => Run(host.Controller<CatalogController>().ChangeOutcomeSet(host.Fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = firstVersionId, Confirm = true }, default));
        },
        ["ExamsController.UploadFiles"] = host => Ready(() => Run(host.Controller<ExamsController>().UploadFiles(host.Fixture.ExamId, new ExamFileUploadRequest
        {
            OpticalFile = AuditScenarioHost.TextFile("optik.txt", "100000001AABABABABABABABABABABABABA\n"),
            ClassListFiles = [ClassList()]
        }, default))),
        ["ExamsController.UploadOpenEndedClassList"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(false);
            return () => Run(host.Controller<ExamsController>().UploadOpenEndedClassList(examId, [ClassList()], default));
        },
        ["ExamsController.DeleteExam"] = host => Ready(() => Run(host.Controller<ExamsController>().DeleteExam(host.Fixture.ExamId, default))),
        ["ExamsController.RemoveFiles"] = host => Ready(() => Run(host.Controller<ExamsController>().RemoveFiles(host.Fixture.ExamId, "optical", default))),
        ["ExamsController.UpdateAnswerKey"] = host => Ready(() => Run(host.Controller<ExamsController>().UpdateAnswerKey(host.Fixture.ExamId, Key(), default))),
        ["ExamsController.UpdateBooklets"] = host => Ready(() => Run(host.Controller<ExamsController>().UpdateBooklets(host.Fixture.ExamId, Key(), default))),
        ["ExamsController.RunMatching"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            return () => Run(host.Controller<ExamsController>().RunMatching(host.Fixture.ExamId, default));
        },
        ["ExamsController.CreateManualMatch"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            return () => Run(host.Controller<ExamsController>().CreateManualMatch(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default));
        },
        ["ExamsController.MarkAbsent"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            return () => Run(host.Controller<ExamsController>().MarkAbsent(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentThree }, default));
        },
        ["ExamsController.IgnoreOptical"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            return () => Run(host.Controller<ExamsController>().IgnoreOptical(host.Fixture.ExamId, new IgnoreOpticalRequest { OpticalExamRecordId = host.StrayRecordId }, default));
        },
        ["ExamsController.AcceptMatchSuggestion"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().RunAsync(host.Fixture.ExamId, default);
            return () => Run(host.Controller<ExamsController>().AcceptMatchSuggestion(host.Fixture.ExamId, new AcceptSuggestionRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default));
        },
        ["ExamsController.AcceptAbsentSuggestions"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().RunAsync(host.Fixture.ExamId, default);
            return () => Run(host.Controller<ExamsController>().AcceptAbsentSuggestions(host.Fixture.ExamId, default));
        },
        ["ExamsController.RemoveManualMatch"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().CreateManualAsync(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default);
            var matchId = await host.Context.StudentMatches.Where(item => item.ImportedStudentId == students.StudentTwo).Select(item => item.Id).SingleAsync();
            return () => Run(host.Controller<ExamsController>().RemoveManualMatch(host.Fixture.ExamId, matchId, default));
        },
        ["ExamsController.ConfirmMatching"] = async host =>
        {
            await host.AddMatchedStudentsAsync();
            return () => Run(host.Controller<ExamsController>().ConfirmMatching(host.Fixture.ExamId, default));
        },
        ["ExamsController.CalculateGrades"] = async host =>
        {
            await host.AddMatchedStudentsAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, Key(), default);
            return () => Run(host.Controller<ExamsController>().CalculateGrades(host.Fixture.ExamId, default));
        },
        ["ExamsController.UpdateGrade"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            return () => Run(host.Controller<ExamsController>().UpdateGrade(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default));
        },
        ["ExamsController.AddBonus"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            return () => Run(host.Controller<ExamsController>().AddBonus(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [students.StudentThree], Amount = 5, IdempotencyKey = "bonus-arsiv", Reason = Reason }, default));
        },
        ["ExamsController.ImportProjectGrades"] = async host =>
        {
            await host.AddScoredExamAsync();
            var file = AuditScenarioHost.Workbook("proje.xlsx", ["Öğrenci No", "Proje Notu"], [AuditScenarioHost.ClassNumberOne, "80"]);
            return () => Run(host.Controller<ExamsController>().ImportProjectGrades(host.Fixture.ExamId, file, default));
        },
        ["ExamsController.SaveBookletMappings"] = async host =>
        {
            await host.AddScoredExamAsync();
            return () => Run(host.Controller<ExamsController>().SaveBookletMappings(host.Fixture.ExamId, new SaveBookletQuestionMappingsRequest(), default));
        },
        ["ExamsController.ApproveCancellationSuggestion"] = async host =>
        {
            var suggestionId = await AddSuggestionAsync(host);
            return () => Run(host.Controller<ExamsController>().ApproveCancellationSuggestion(host.Fixture.ExamId, suggestionId, default));
        },
        ["ExamsController.RejectCancellationSuggestion"] = async host =>
        {
            var suggestionId = await AddSuggestionAsync(host);
            return () => Run(host.Controller<ExamsController>().RejectCancellationSuggestion(host.Fixture.ExamId, suggestionId, default));
        },
        ["ExamsController.ApplyReverseBookletMapping"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
            return () => Run(host.Controller<ExamsController>().ApplyReverseBookletMapping(host.Fixture.ExamId, new ReverseBookletMappingRequest { BookletCode = "B" }, default));
        },
        ["ExamsController.SaveLearningOutcomeMappings"] = async host =>
        {
            await host.AddScoredExamAsync();
            return () => Run(host.Controller<ExamsController>().SaveLearningOutcomeMappings(host.Fixture.ExamId, new SaveLearningOutcomeMappingsRequest(), default));
        },
        ["ExamCommentaryController.Save"] = async host =>
        {
            await host.CompleteScoredExamAsync();
            return () => Run(host.Controller<ExamCommentaryController>().Save(host.Fixture.ExamId, new SaveCommentaryRequest { Text = "Sınav hedeflenen düzeyde geçti." }, default));
        },
        ["TermCommentaryController.Draft"] = async host =>
        {
            await host.CompleteTermAsync();
            ((FakeAiClient)host.Service<IAiClient>()).Respond = _ => "{\"summary\":\"Dönem değerlendirmesi.\",\"strengths\":[],\"weaknesses\":[],\"suggestions\":[]}";
            return () => Run(host.Controller<TermCommentaryController>().Draft(host.Fixture.CourseId, default));
        },
        ["TermCommentaryController.Save"] = async host =>
        {
            await host.CompleteTermAsync();
            return () => Run(host.Controller<TermCommentaryController>().Save(host.Fixture.CourseId, new SaveCommentaryRequest { Text = "Dönem hedeflenen düzeyde geçti." }, default));
        },
        ["ExamsController.CompleteExam"] = async host =>
        {
            await host.AddScoredExamAsync();
            var outcome = await host.Service<ILearningOutcomeService>().CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
            var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2] }] } };
            return () => Run(host.Controller<ExamsController>().CompleteExam(host.Fixture.ExamId, request, default));
        },
        ["ExamsController.SaveOpenEndedSettings"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(true);
            return () => Run(host.Controller<ExamsController>().SaveOpenEndedSettings(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default));
        },
        ["ExamsController.SaveOpenEndedGrade"] = async host =>
        {
            var (examId, studentId) = await OpenEndedAsync(host, false);
            return () => Run(host.Controller<ExamsController>().SaveOpenEndedGrade(examId, studentId, new OpenEndedGradeRequest { RawScore = 75, Reason = Reason }, default));
        },
        ["ExamsController.SaveOpenEndedQuestionScores"] = async host =>
        {
            var (examId, studentId) = await OpenEndedAsync(host, true);
            return () => Run(host.Controller<ExamsController>().SaveOpenEndedQuestionScores(examId, new SaveQuestionScoresRequest { Reason = Reason, Students = [new StudentQuestionScoresInput { ImportedStudentId = studentId, Scores = [new QuestionScoreInput { QuestionNumber = 1, Points = 40 }] }] }, default));
        },
        ["ExamsController.ImportOpenEndedGrades"] = async host =>
        {
            var (examId, _) = await OpenEndedAsync(host, false);
            var file = AuditScenarioHost.Workbook("not.xlsx", ["Öğrenci No", "Sınav Notu"], [AuditScenarioHost.ClassNumberOne, "70"]);
            return () => Run(host.Controller<ExamsController>().ImportOpenEndedGrades(examId, file, default));
        },
        ["ExamsController.SaveReportInfo"] = host => Ready(() => Run(host.Controller<ExamsController>().SaveReportInfo(host.Fixture.ExamId, new SaveExamReportInfoRequest { EvaluationNote = "Konu tekrarı yapılacak" }, default))),
        ["AuditController.Undo"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
            var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted).Select(item => item.Id).SingleAsync();
            return () => Run(host.Controller<AuditController>().Undo(entryId, new UndoAuditEntryRequest { Reason = Reason }, default));
        },
        ["BookletMappingSuggestionsController.Suggest"] = async host =>
        {
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 4, ("A", "AAAA"), ("B", "AAAA")), default);
            foreach (var code in new[] { "A", "B" })
            {
                using var content = QuestionPaper().OpenReadStream();
                var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default, code);
                var option = new ApprovedOptionInput { Label = "A", Text = "seçenek" };
                var question = new ApprovedQuestionInput { Number = 1, Text = "Bir soru", Answer = "A", Options = [option] };
                await host.Service<IQuestionPaperService>().ApproveAsync(host.Fixture.ExamId, upload!.Paper.Id, new ApproveQuestionPaperRequest { Questions = [question] }, default);
            }

            return () => Run(host.Controller<BookletMappingSuggestionsController>().Suggest(host.Fixture.ExamId, default));
        },
        ["BookletMappingSuggestionsController.Approve"] = async host =>
        {
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 4, ("A", "AAAA"), ("B", "AAAA")), default);
            var items = new List<ApproveBookletSuggestionItem> { new() { BookletCode = "B", ReferenceQuestionNumber = 1, BookletQuestionNumber = 2 } };
            return () => Run(host.Controller<BookletMappingSuggestionsController>().Approve(host.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = items }, default));
        },
        ["BookletMappingSuggestionsController.Reject"] = host => Ready(() => Run(host.Controller<BookletMappingSuggestionsController>().Reject(host.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default))),
        ["QuestionPapersController.Upload"] = host => Ready(() => Run(host.Controller<QuestionPapersController>().Upload(host.Fixture.ExamId, QuestionPaper(), default))),
        ["QuestionPapersController.AiParse"] = async host =>
        {
            using var content = QuestionPaper().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            return () => Run(host.Controller<QuestionPapersController>().AiParse(host.Fixture.ExamId, upload!.Paper.Id, default));
        },
        ["QuestionPapersController.Approve"] = async host =>
        {
            using var content = QuestionPaper().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            return () => Run(host.Controller<QuestionPapersController>().Approve(host.Fixture.ExamId, upload!.Paper.Id, new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Answer = "A" }] }, default));
        },
        ["QuestionPapersController.Delete"] = async host =>
        {
            using var content = QuestionPaper().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            return () => Run(host.Controller<QuestionPapersController>().Delete(host.Fixture.ExamId, upload!.Paper.Id, default));
        },
        ["OpticalTemplatesController.BindToExam"] = async host =>
        {
            var other = await host.Service<IOpticalTemplateService>().CreateAsync(new SaveOpticalTemplateRequest { Name = "Bağlanacak şablon", StudentNumberStart = 0, StudentNumberLength = 9, BookletTypeStart = 9, BookletTypeLength = 1, AnswersStart = 10, AnswersLength = 25 }, default);
            var import = await host.Context.ExamImports.SingleAsync(item => item.ExamId == host.Fixture.ExamId);
            import.OpticalFileName = string.Empty;
            await host.Context.SaveChangesAsync();
            return () => Run(host.Controller<OpticalTemplatesController>().BindToExam(host.Fixture.ExamId, new BindExamTemplateRequest { TemplateId = other.Id }, default));
        },
        ["ReportSubmissionsController.Submit"] = async host =>
        {
            await host.PrepareSubmittableAsync();
            return () => Run(host.Controller<ReportSubmissionsController>().Submit(host.Fixture.CourseId, default));
        },
        ["ReportSubmissionsController.Withdraw"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            return () => Run(host.Controller<ReportSubmissionsController>().Withdraw(host.Fixture.CourseId, default));
        },
        ["ReportSubmissionsController.RequestRevision"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            host.As(AccessRole.OwnDepartmentHead);
            return () => Run(host.Controller<ReportSubmissionsController>().RequestRevision(host.Fixture.CourseId, new RequestReportRevisionRequest { Note = Reason }, default));
        },
        ["ReportSubmissionsController.Accept"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            host.As(AccessRole.OwnDepartmentHead);
            return () => Run(host.Controller<ReportSubmissionsController>().Accept(host.Fixture.CourseId, default));
        },
        ["CourseFileController.SaveEvaluation"] = host => Ready(() => Run(host.Controller<CourseFileController>().SaveEvaluation(host.Fixture.CourseId, new SaveCourseEvaluationRequest { Measures = "Ek uygulama saati" }, default))),
        ["CoursesController.SaveAssessmentPlan"] = host => Ready(() => Run(host.Controller<CoursesController>().SaveAssessmentPlan(host.Fixture.CourseId, new SaveAssessmentPlanRequest { MidtermWeight = 30, FinalWeight = 70, Reason = Reason }, default))),
        ["CoursesController.UpdateCourse"] = async host =>
        {
            var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2027-2028" };
            host.Context.AcademicYears.Add(year);
            await host.Context.SaveChangesAsync();
            host.As(AccessRole.OwnDepartmentHead);
            return () => Run(host.Controller<CoursesController>().UpdateCourse(host.Fixture.CourseId, new UpdateCourseRequest { Code = "ERS101", Name = "Taşınan", AcademicYearId = year.Id }, default));
        }
    };

    public static IEnumerable<object[]> LockedEndpoints() => TermLocked.Keys.Select(key => new object[] { key });

    private static IReadOnlyList<string> FindUnclassified(IEnumerable<MethodInfo> actions)
    {
        return actions
            .Select(AuditCoverage.Key)
            .Where(key => TermLocked.ContainsKey(key) == NotTermBound.ContainsKey(key))
            .ToList();
    }

    [Fact]
    public void H18_EveryMutatingEndpointIsClassifiedForArchive()
    {
        var actions = AuditCoverage.MutatingActions(AuditCoverage.ProductionControllers());
        var keys = actions.Select(AuditCoverage.Key).ToHashSet();

        Assert.Empty(FindUnclassified(actions));
        Assert.All(TermLocked.Keys.Concat(NotTermBound.Keys), key => Assert.Contains(key, keys));
    }

    [Fact]
    public void H18_UnclassifiedNewEndpointFailsTheScan()
    {
        var actions = AuditCoverage.MutatingActions([typeof(NewController)]);

        Assert.Equal(["NewController.Write"], FindUnclassified(actions));
    }

    [Theory]
    [MemberData(nameof(LockedEndpoints))]
    public async Task H18_EndpointScenarioSucceedsInOpenTerm(string key)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var act = await TermLocked[key](host);

        Assert.IsType<OkObjectResult>(await act());
    }

    [Theory]
    [MemberData(nameof(LockedEndpoints))]
    public async Task H18_ArchivedTermRejectsEveryGradeWriteEndpoint(string key)
    {
        await AssertRejectedAsync(key, TermStatus.Archived, "rşiv");
    }

    [Theory]
    [MemberData(nameof(LockedEndpoints))]
    public async Task KK7_ClosedTermRejectsExamWrites(string key)
    {
        await AssertRejectedAsync(key, TermStatus.Closed, "apalı");
    }

    private static async Task AssertRejectedAsync(string key, TermStatus status, string messagePart)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var act = await TermLocked[key](host);
        var term = await host.Context.Terms.SingleAsync(item => item.Id == host.Fixture.TermId);
        term.Status = status;
        await host.Context.SaveChangesAsync();
        var before = await SnapshotAsync(host);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => act());

        Assert.Contains(messagePart, exception.Message);
        Assert.Equal(before, await SnapshotAsync(host));
    }

    private static async Task<string> SnapshotAsync(AuditScenarioHost host)
    {
        var text = new StringBuilder();
        var tables = host.Context.Model.GetEntityTypes().Select(item => item.GetTableName()!).Distinct().OrderBy(item => item, StringComparer.Ordinal);
        foreach (var table in tables)
        {
            await using var command = host.Context.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();
            while (await reader.ReadAsync())
            {
                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                rows.Add(string.Join('|', values.Select(value => value is byte[] bytes ? Convert.ToBase64String(bytes) : value.ToString())));
            }
            rows.Sort(StringComparer.Ordinal);
            text.AppendLine(table).AppendJoin('\n', rows).AppendLine();
        }
        return text.ToString();
    }

    private static Task<Func<Task<ActionResult?>>> Ready(Func<Task<ActionResult?>> act) => Task.FromResult(act);

    private static async Task<ActionResult?> Run<T>(Task<ActionResult<T>> call) => (await call).Result;

    private static UpdateAnswerKeyRequest Key() => ScoringFixture.KeyRequest(100, 2, ("A", "AB"));

    private static IFormFile ClassList() => AuditScenarioHost.Workbook("sinif.xlsx", ["Öğrenci No", "Ad", "Soyad"], [AuditScenarioHost.ClassNumberOne, "Ali", "Kaya"]);

    private static IFormFile QuestionPaper()
    {
        var bytes = QuestionPaperFixtures.Read("soru-kagidi.pdf");
        return new FormFile(new System.IO.MemoryStream(bytes), 0, bytes.Length, "file", "soru-kagidi.pdf");
    }

    private static async Task<(Guid ExamId, Guid StudentId)> OpenEndedAsync(AuditScenarioHost host, bool perQuestion)
    {
        var examId = await host.AddOpenEndedExamAsync(true);
        var settings = new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100, DistributeEqually = perQuestion };
        await host.Service<IOpenEndedService>().SaveSettingsAsync(examId, settings, default);
        var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
        return (examId, studentId);
    }

    private static async Task<Guid> AddSuggestionAsync(AuditScenarioHost host)
    {
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
        var suggestion = new QuestionCancellationSuggestion { Id = Guid.NewGuid(), ExamId = host.Fixture.ExamId, SourceBookletCode = "A", SourceQuestionNumber = 1, TargetBookletCode = "B", TargetQuestionNumber = 1, Policy = QuestionCancellationPolicy.AwardFullPoints, Status = CancellationSuggestionStatus.Pending, CreatedAt = DateTime.UtcNow };
        host.Context.QuestionCancellationSuggestions.Add(suggestion);
        await host.Context.SaveChangesAsync();
        return suggestion.Id;
    }

    private sealed class NewController : ControllerBase
    {
        [HttpPost("new")]
        public void Write() => throw new NotSupportedException();
    }
}
