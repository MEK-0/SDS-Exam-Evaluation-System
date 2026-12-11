// K29 kapsam testi için her controller eyleminin sentetik istek senaryosunu tanımlar.
using System.IO;
using Microsoft.AspNetCore.Http;
using SDS.Application.ExamCommentary;
using SDS.Application.Tour;
using SDS.Application.AiSuggestions;
using SDS.Application.QuestionPapers;
using SDS.Application.ReportSubmissions;
using SDS.Application.SystemAdministration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Api.Models;
using SDS.Application.Admin;
using SDS.Application.AnswerKeys;
using SDS.Application.BookletMapping;
using SDS.Application.AssessmentPlans;
using SDS.Application.Audit;
using SDS.Application.Auth;
using SDS.Application.Bologna;
using SDS.Application.Catalog;
using SDS.Application.Coordinators;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.Matching;
using SDS.Application.OpenEnded;
using SDS.Application.Reports;
using SDS.Application.Organization;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;

namespace SDS.Tests;

internal static class AuditScenarios
{
    private const string Reason = "Sentetik istek gerekçesi";

    public static readonly IReadOnlyDictionary<string, Func<AuditScenarioHost, Task>> All = new Dictionary<string, Func<AuditScenarioHost, Task>>
    {
        ["AuthController.Login"] = host =>
        {
            host.AsAnonymous();
            return host.ActAsync(() => host.Controller<AuthController>().Login(new LoginRequest { Username = "bilinmeyen@sds.local", Password = "Yanlis.Parola1" }, default), requireOk: false);
        },
        ["AuthController.ForgotPassword"] = host =>
        {
            host.AsAnonymous();
            return host.ActAsync(() => host.Controller<AuthController>().ForgotPassword(new ForgotPasswordRequest { Username = "bilinmeyen@sds.local" }, default));
        },
        ["AuthController.ChangePassword"] = async host =>
        {
            var userId = await host.AddUserWithPasswordAsync("Eski.Parola1");
            host.AsUser(userId);
            await host.ActAsync(() => host.Controller<AuthController>().ChangePassword(new ChangePasswordRequest { CurrentPassword = "Eski.Parola1", NewPassword = "Yeni.Parola2" }, default));
        },
        ["MeController.SaveTour"] = async host =>
        {
            var userId = await host.AddUserWithPasswordAsync("Eski.Parola1");
            host.AsUser(userId);
            await host.ActAsync(() => host.Controller<MeController>().SaveTour(new SaveTourPreferencesRequest { TourDisabled = true, CompletedTours = ["welcome-instructor"] }, default));
        },
        ["AdminController.CreateUser"] = host => host.ActAsync(() => host.Controller<AdminController>().CreateUser(new CreateManagedUserRequest { FirstName = "Yeni", LastName = "Kişi", Username = "yenikisi@sds.local", Role = UserRole.Instructor, DepartmentId = host.Fixture.OwnDepartmentId }, default)),
        ["AdminController.UpdateUser"] = host => host.ActAsync(() => host.Controller<AdminController>().UpdateUser(host.Fixture.NewcomerId, new UpdateManagedUserRequest { FirstName = "Güncel", LastName = "Kişi", Username = "yeni1@sds.local", Role = UserRole.Instructor, DepartmentId = host.Fixture.OwnDepartmentId, IsActive = true }, default)),
        ["AdminController.AssignCourse"] = host => host.AsThen(AccessRole.OwnDepartmentHead, () => host.ActAsync(() => host.Controller<AdminController>().AssignCourse(host.Fixture.SecondNewcomerId, host.Fixture.CourseId, default))),
        ["AdminController.RemoveCourse"] = host => host.AsThen(AccessRole.OwnDepartmentHead, () => host.ActAsync(() => host.Controller<AdminController>().RemoveCourse(host.Fixture.NewcomerId, host.Fixture.CourseId, default))),
        ["AdminController.ApprovePasswordReset"] = async host =>
        {
            var requestId = await AddResetRequestAsync(host);
            await host.ActAsync(() => host.Controller<AdminController>().ApprovePasswordReset(requestId, default));
        },
        ["AdminController.RejectPasswordReset"] = async host =>
        {
            var requestId = await AddResetRequestAsync(host);
            await host.ActAsync(() => host.Controller<AdminController>().RejectPasswordReset(requestId, default));
        },
        ["AdminController.UpdateGradingPolicy"] = host => host.ActAsync(() => host.Controller<AdminController>().UpdateGradingPolicy(new UpdateGradingPolicyRequest { AaMinimum = 90, BaMinimum = 85, BbMinimum = 80, CbMinimum = 70, CcMinimum = 60, DcMinimum = 50, MidtermWeight = 40, FinalWeight = 60, MakeUpWeight = 60, Reason = Reason }, default)),
        ["AdminController.UpdateOpticalSettings"] = async host =>
        {
            await AssignTemplateToOwnFacultyAsync(host);
            await host.Service<IOpticalTemplateService>().SetDefaultAsync(host.Fixture.TemplateId, default);
            await host.ActAsync(() => host.Controller<AdminController>().UpdateOpticalSettings(new UpdateOpticalSystemSettingsRequest { StudentNumberStart = 0, StudentNumberLength = 9, BookletTypeStart = 9, BookletTypeLength = 1, AnswersStart = 10, AnswersLength = 25, EncodingName = "utf-8" }, default));
        },
        ["ReportSubmissionsController.Submit"] = async host =>
        {
            await host.PrepareSubmittableAsync();
            await host.ActAsync(() => host.Controller<ReportSubmissionsController>().Submit(host.Fixture.CourseId, default));
        },
        ["ReportSubmissionsController.Withdraw"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            await host.ActAsync(() => host.Controller<ReportSubmissionsController>().Withdraw(host.Fixture.CourseId, default));
        },
        ["ReportSubmissionsController.RequestRevision"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            host.As(AccessRole.OwnDepartmentHead);
            await host.ActAsync(() => host.Controller<ReportSubmissionsController>().RequestRevision(host.Fixture.CourseId, new RequestReportRevisionRequest { Note = Reason }, default));
        },
        ["ReportSubmissionsController.Accept"] = async host =>
        {
            await host.Fixture.SubmitReportAsync();
            host.As(AccessRole.OwnDepartmentHead);
            await host.ActAsync(() => host.Controller<ReportSubmissionsController>().Accept(host.Fixture.CourseId, default));
        },
        ["CourseFileController.SaveEvaluation"] = host => host.ActAsync(() => host.Controller<CourseFileController>().SaveEvaluation(host.Fixture.CourseId, new SaveCourseEvaluationRequest { Evaluation = "Dönem verimli geçti", Measures = "Ek uygulama saati" }, default)),
        ["AuditController.Undo"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            await host.Service<IGradeService>().UpdateAsync(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default);
            var entryId = await host.Context.AuditEntries.Where(item => item.Action == AuditActions.GradeAdjusted).Select(item => item.Id).SingleAsync();
            await host.ActAsync(() => host.Controller<AuditController>().Undo(entryId, new UndoAuditEntryRequest { Reason = Reason }, default));
        },
        ["BolognaController.PreviewFromBologna"] = host => host.ActAsync(() => host.Controller<BolognaController>().PreviewFromBologna(host.Fixture.OwnDepartmentId, default)),
        ["BolognaController.PreviewFromFile"] = host => host.ActAsync(() => host.Controller<BolognaController>().PreviewFromFile(host.Fixture.OwnDepartmentId, AuditScenarioHost.TextFile("v1.json", BolognaFixtures.Read("v1.json")), default)),
        ["BolognaController.Apply"] = async host =>
        {
            var preview = await host.Service<IBolognaImportService>().PreviewFromBolognaAsync(host.Fixture.OwnDepartmentId, default);
            await host.ActAsync(() => host.Controller<BolognaController>().Apply(host.Fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = ["3301151"] }, default));
        },
        ["CatalogController.ChangeOutcomeSet"] = async host =>
        {
            var catalogCourseId = await host.Context.Courses.Where(item => item.Id == host.Fixture.CourseId).Select(item => item.CatalogCourseId).SingleAsync();
            var version = TestCatalog.AddVersion(host.Context, catalogCourseId, 1, LearningOutcomeSource.Json, "Temel kavramları uygular");
            await host.Context.SaveChangesAsync();
            await host.ActAsync(() => host.Controller<CatalogController>().ChangeOutcomeSet(host.Fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = version.Id, Confirm = true }, default));
        },
        ["CoursesController.SaveAssessmentPlan"] = host => host.ActAsync(() => host.Controller<CoursesController>().SaveAssessmentPlan(host.Fixture.CourseId, new SaveAssessmentPlanRequest { MidtermWeight = 30, FinalWeight = 70, Reason = Reason }, default)),
        ["CoursesController.CreateCourse"] = host => host.ActAsync(() => host.Controller<CoursesController>().CreateCourse(TestCatalog.OpenRequest(host.Context, host.Fixture.OwnDepartmentId, host.Fixture.TermId, "YENI101"), default)),
        ["CoursesController.OpenTermCourses"] = host =>
        {
            TestCatalog.AddCatalogCourse(host.Context, host.Fixture.OwnDepartmentId, "GUZ101", season: TermSeason.Fall);
            return host.ActAsync(() => host.Controller<CoursesController>().OpenTermCourses(new OpenTermCoursesRequest { DepartmentId = host.Fixture.OwnDepartmentId, TermId = host.Fixture.TermId }, default));
        },
        ["CoordinatorsController.CreateAccounts"] = async host =>
        {
            var course = TestCatalog.AddCatalogCourse(host.Context, host.Fixture.OwnDepartmentId, "KOR101");
            course.CoordinatorUsername = "kurgu.ornekoglu@sds.local";
            course.CoordinatorName = "Kurgu Örnekoğlu";
            await host.Context.SaveChangesAsync();
            await host.ActAsync(() => host.Controller<CoordinatorsController>().CreateAccounts(host.Fixture.OwnDepartmentId, new CreateCoordinatorAccountsRequest { Usernames = ["kurgu.ornekoglu@sds.local"] }, default));
        },
        ["CoursesController.UpdateCourse"] = host => host.ActAsync(() => host.Controller<CoursesController>().UpdateCourse(host.Fixture.CourseId, new UpdateCourseRequest { Code = "ERS101", Name = "Yeni ad", AcademicYearId = host.Fixture.AcademicYearId }, default)),
        ["CoursesController.AssignInstructor"] = host => host.ActAsync(() => host.Controller<CoursesController>().AssignInstructor(host.Fixture.CourseId, new AssignInstructorRequest(host.Fixture.SecondNewcomerId), default)),
        ["CoursesController.AddAssistant"] = host => host.ActAsync(() => host.Controller<CoursesController>().AddAssistant(host.Fixture.CourseId, new AddAssistantRequest(host.Fixture.SecondNewcomerId), default)),
        ["CoursesController.RemoveAssistant"] = host => host.ActAsync(() => host.Controller<CoursesController>().RemoveAssistant(host.Fixture.CourseId, host.Fixture.NewcomerId, default)),
        ["ExamsController.SaveReportInfo"] = host => host.ActAsync(() => host.Controller<ExamsController>().SaveReportInfo(host.Fixture.ExamId, new SaveExamReportInfoRequest { EvaluationNote = "Düşük başarılı konular tekrar edilecek" }, default)),
        ["ExamsController.CreateExam"] = host => host.ActAsync(() => host.Controller<ExamsController>().CreateExam(host.Fixture.CourseId, new CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = host.Fixture.TemplateId }, default)),
        ["QuestionPapersController.Upload"] = host => host.ActAsync(() => host.Controller<QuestionPapersController>().Upload(host.Fixture.ExamId, QuestionPaperFile(), default)),
        ["OutcomeSuggestionsController.Suggest"] = async host =>
        {
            using var content = QuestionPaperFile().OpenReadStream();
            await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            var outcome = await host.Service<ILearningOutcomeService>().CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Algoritma çözümler" }, default);
            ((FakeAiClient)host.Service<IAiClient>()).Respond = _ => "{\"questions\":[{\"questionNumber\":1,\"outcomeCodes\":[\"" + outcome!.Code + "\"],\"confidence\":0.7,\"reason\":\"Uygun.\"}]}";
            await host.ActAsync(() => host.Controller<OutcomeSuggestionsController>().Suggest(host.Fixture.ExamId, default));
        },
        ["ExamCommentaryController.Draft"] = async host =>
        {
            await host.CompleteScoredExamAsync();
            ((FakeAiClient)host.Service<IAiClient>()).Respond = _ => "{\"summary\":\"Genel değerlendirme.\",\"suggestions\":[]}";
            await host.ActAsync(() => host.Controller<ExamCommentaryController>().Draft(host.Fixture.ExamId, default));
        },
        ["ExamCommentaryController.Save"] = async host =>
        {
            await host.CompleteScoredExamAsync();
            await host.ActAsync(() => host.Controller<ExamCommentaryController>().Save(host.Fixture.ExamId, new SaveCommentaryRequest { Text = "Sınav hedeflenen düzeyde geçti." }, default));
        },
        ["TermCommentaryController.Draft"] = async host =>
        {
            await host.CompleteTermAsync();
            ((FakeAiClient)host.Service<IAiClient>()).Respond = _ => "{\"summary\":\"Dönem değerlendirmesi.\",\"strengths\":[],\"weaknesses\":[],\"suggestions\":[]}";
            await host.ActAsync(() => host.Controller<TermCommentaryController>().Draft(host.Fixture.CourseId, default));
        },
        ["TermCommentaryController.Save"] = async host =>
        {
            await host.CompleteTermAsync();
            await host.ActAsync(() => host.Controller<TermCommentaryController>().Save(host.Fixture.CourseId, new SaveCommentaryRequest { Text = "Dönem hedeflenen düzeyde geçti." }, default));
        },
        ["OutcomeSuggestionsController.Accepted"] = host => host.ActAsync(() => host.Controller<OutcomeSuggestionsController>().Accepted(host.Fixture.ExamId, new AcceptedSuggestionsRequest { AcceptedCount = 2, ChangedCount = 1 }, default)),
        ["QuestionPapersController.AiParse"] = async host =>
        {
            using var content = QuestionPaperFile().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            await host.ActAsync(() => host.Controller<QuestionPapersController>().AiParse(host.Fixture.ExamId, upload!.Paper.Id, default));
        },
        ["QuestionPapersController.Approve"] = async host =>
        {
            using var content = QuestionPaperFile().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            await host.ActAsync(() => host.Controller<QuestionPapersController>().Approve(host.Fixture.ExamId, upload!.Paper.Id, new ApproveQuestionPaperRequest { Questions = [new ApprovedQuestionInput { Number = 1, Answer = "A" }] }, default));
        },
        ["QuestionPapersController.Delete"] = async host =>
        {
            using var content = QuestionPaperFile().OpenReadStream();
            var upload = await host.Service<IQuestionPaperService>().UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default);
            await host.ActAsync(() => host.Controller<QuestionPapersController>().Delete(host.Fixture.ExamId, upload!.Paper.Id, default));
        },
        ["BookletMappingSuggestionsController.Suggest"] = async host =>
        {
            await ApproveBookletPapersAsync(host);
            await host.ActAsync(() => host.Controller<BookletMappingSuggestionsController>().Suggest(host.Fixture.ExamId, default));
        },
        ["BookletMappingSuggestionsController.Approve"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
            var items = new List<ApproveBookletSuggestionItem> { new() { BookletCode = "B", ReferenceQuestionNumber = 1, BookletQuestionNumber = 2, ChoiceMap = "A>B,B>A,C>C,D>D,E>E" } };
            await host.ActAsync(() => host.Controller<BookletMappingSuggestionsController>().Approve(host.Fixture.ExamId, new ApproveBookletSuggestionsRequest { Items = items }, default));
        },
        ["BookletMappingSuggestionsController.Reject"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
            await host.ActAsync(() => host.Controller<BookletMappingSuggestionsController>().Reject(host.Fixture.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default));
        },
        ["ExamsController.UploadFiles"] = host => host.ActAsync(() => host.Controller<ExamsController>().UploadFiles(host.Fixture.ExamId, new ExamFileUploadRequest
        {
            OpticalFile = AuditScenarioHost.TextFile("optik.txt", "100000001AABABABABABABABABABABABABA\n"),
            ClassListFiles = [AuditScenarioHost.Workbook("sinif.xlsx", ["Öğrenci No", "Ad", "Soyad"], [AuditScenarioHost.ClassNumberOne, "Ali", "Kaya"])]
        }, default)),
        ["ExamsController.UploadOpenEndedClassList"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(false);
            await host.ActAsync(() => host.Controller<ExamsController>().UploadOpenEndedClassList(examId, [AuditScenarioHost.Workbook("sinif.xlsx", ["Öğrenci No", "Ad", "Soyad"], [AuditScenarioHost.ClassNumberOne, "Ali", "Kaya"])], default));
        },
        ["ExamsController.DeleteExam"] = host => host.ActAsync(() => host.Controller<ExamsController>().DeleteExam(host.Fixture.ExamId, default)),
        ["ExamsController.RemoveFiles"] = host => host.ActAsync(() => host.Controller<ExamsController>().RemoveFiles(host.Fixture.ExamId, "optical", default)),
        ["ExamsController.UpdateAnswerKey"] = host => host.ActAsync(() => host.Controller<ExamsController>().UpdateAnswerKey(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default)),
        ["ExamsController.UpdateBooklets"] = host => host.ActAsync(() => host.Controller<ExamsController>().UpdateBooklets(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default)),
        ["ExamsController.RunMatching"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().RunMatching(host.Fixture.ExamId, default));
        },
        ["ExamsController.CreateManualMatch"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().CreateManualMatch(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default));
        },
        ["ExamsController.MarkAbsent"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().MarkAbsent(host.Fixture.ExamId, new MarkAbsentRequest { ImportedStudentId = students.StudentThree }, default));
        },
        ["ExamsController.IgnoreOptical"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().IgnoreOptical(host.Fixture.ExamId, new IgnoreOpticalRequest { OpticalExamRecordId = host.StrayRecordId }, default));
        },
        ["ExamsController.AcceptMatchSuggestion"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().RunAsync(host.Fixture.ExamId, default);
            await host.ActAsync(() => host.Controller<ExamsController>().AcceptMatchSuggestion(host.Fixture.ExamId, new AcceptSuggestionRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default));
        },
        ["ExamsController.AcceptAbsentSuggestions"] = async host =>
        {
            await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().RunAsync(host.Fixture.ExamId, default);
            await host.ActAsync(() => host.Controller<ExamsController>().AcceptAbsentSuggestions(host.Fixture.ExamId, default));
        },
        ["ExamsController.RemoveManualMatch"] = async host =>
        {
            var students = await host.AddUnmatchedStudentsAsync();
            await host.Service<IStudentMatchingService>().CreateManualAsync(host.Fixture.ExamId, new ManualMatchRequest { ImportedStudentId = students.StudentTwo, OpticalExamRecordId = host.SimilarRecordId }, default);
            var matchId = await host.Context.StudentMatches.Where(item => item.ImportedStudentId == students.StudentTwo).Select(item => item.Id).SingleAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().RemoveManualMatch(host.Fixture.ExamId, matchId, default));
        },
        ["ExamsController.ConfirmMatching"] = async host =>
        {
            await host.AddMatchedStudentsAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().ConfirmMatching(host.Fixture.ExamId, default));
        },
        ["ExamsController.CalculateGrades"] = async host =>
        {
            await host.AddMatchedStudentsAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default);
            await host.ActAsync(() => host.Controller<ExamsController>().CalculateGrades(host.Fixture.ExamId, default));
        },
        ["ExamsController.UpdateGrade"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().UpdateGrade(host.Fixture.ExamId, students.StudentOne, new UpdateGradeRequest { AdjustedScore = 40, Reason = Reason }, default));
        },
        ["ExamsController.AddBonus"] = async host =>
        {
            var students = await host.AddScoredExamAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().AddBonus(host.Fixture.ExamId, new BonusRequest { ImportedStudentIds = [students.StudentOne], Amount = 5, IdempotencyKey = "bonus-k29", Reason = Reason }, default));
        },
        ["ExamsController.ImportProjectGrades"] = async host =>
        {
            await host.AddScoredExamAsync();
            var file = AuditScenarioHost.Workbook("proje.xlsx", ["Öğrenci No", "Proje Notu"], [AuditScenarioHost.ClassNumberOne, "80"]);
            await host.ActAsync(() => host.Controller<ExamsController>().ImportProjectGrades(host.Fixture.ExamId, file, default));
        },
        ["ExamsController.CreateLearningOutcome"] = host => host.ActAsync(() => host.Controller<ExamsController>().CreateLearningOutcome(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default)),
        ["ExamsController.SaveBookletMappings"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().SaveBookletMappings(host.Fixture.ExamId, new SaveBookletQuestionMappingsRequest(), default));
        },
        ["ExamsController.ApproveCancellationSuggestion"] = async host =>
        {
            var suggestionId = await AddSuggestionAsync(host);
            await host.ActAsync(() => host.Controller<ExamsController>().ApproveCancellationSuggestion(host.Fixture.ExamId, suggestionId, default));
        },
        ["ExamsController.RejectCancellationSuggestion"] = async host =>
        {
            var suggestionId = await AddSuggestionAsync(host);
            await host.ActAsync(() => host.Controller<ExamsController>().RejectCancellationSuggestion(host.Fixture.ExamId, suggestionId, default));
        },
        ["ExamsController.ApplyReverseBookletMapping"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
            await host.ActAsync(() => host.Controller<ExamsController>().ApplyReverseBookletMapping(host.Fixture.ExamId, new ReverseBookletMappingRequest { BookletCode = "B" }, default));
        },
        ["ExamsController.SaveLearningOutcomeMappings"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().SaveLearningOutcomeMappings(host.Fixture.ExamId, new SaveLearningOutcomeMappingsRequest(), default));
        },
        ["ExamsController.CompleteExam"] = async host =>
        {
            await host.AddScoredExamAsync();
            await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
            await host.Service<IGradeService>().CalculateAsync(host.Fixture.ExamId, default);
            var outcomes = host.Service<ILearningOutcomeService>();
            var outcome = await outcomes.CreateOutcomeAsync(host.Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
            var reverse = await outcomes.ApplyReverseMappingAsync(host.Fixture.ExamId, new ReverseBookletMappingRequest { BookletCode = "B" }, default);
            var request = new CompleteExamRequest
            {
                BookletMappings = new SaveBookletQuestionMappingsRequest { Mappings = reverse!.BookletMappings.Select(item => new BookletMappingInput { ReferenceBookletCode = item.ReferenceBookletCode, BookletCode = item.BookletCode, Items = item.Items.Select(mapping => new BookletQuestionMappingItem(mapping.ReferenceQuestionNumber, mapping.BookletQuestionNumber)).ToList() }).ToList() },
                LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2] }] }
            };
            await host.ActAsync(() => host.Controller<ExamsController>().CompleteExam(host.Fixture.ExamId, request, default));
        },
        ["ExamsController.SaveOpenEndedSettings"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(true);
            await host.ActAsync(() => host.Controller<ExamsController>().SaveOpenEndedSettings(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default));
        },
        ["ExamsController.SaveOpenEndedGrade"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(true);
            await host.Service<IOpenEndedService>().SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default);
            var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().SaveOpenEndedGrade(examId, studentId, new OpenEndedGradeRequest { RawScore = 75, Reason = Reason }, default));
        },
        ["ExamsController.SaveOpenEndedQuestionScores"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(true);
            await host.Service<IOpenEndedService>().SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100, DistributeEqually = true }, default);
            var studentId = await host.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId).Select(item => item.Id).SingleAsync();
            await host.ActAsync(() => host.Controller<ExamsController>().SaveOpenEndedQuestionScores(examId, new SaveQuestionScoresRequest { Reason = Reason, Students = [new StudentQuestionScoresInput { ImportedStudentId = studentId, Scores = [new QuestionScoreInput { QuestionNumber = 1, Points = 40 }] }] }, default));
        },
        ["ExamsController.ImportOpenEndedGrades"] = async host =>
        {
            var examId = await host.AddOpenEndedExamAsync(true);
            await host.Service<IOpenEndedService>().SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default);
            var file = AuditScenarioHost.Workbook("not.xlsx", ["Öğrenci No", "Sınav Notu"], [AuditScenarioHost.ClassNumberOne, "70"]);
            await host.ActAsync(() => host.Controller<ExamsController>().ImportOpenEndedGrades(examId, file, default));
        },
        ["OpticalTemplatesController.Create"] = host => host.ActAsync(() => host.Controller<OpticalTemplatesController>().Create(TemplateRequest("Yeni şablon"), default)),
        ["OpticalTemplatesController.Update"] = async host =>
        {
            await AssignTemplateToOwnFacultyAsync(host);
            await host.ActAsync(() => host.Controller<OpticalTemplatesController>().Update(host.Fixture.TemplateId, TemplateRequest("Güncel şablon"), default));
        },
        ["OpticalTemplatesController.Copy"] = host => host.ActAsync(() => host.Controller<OpticalTemplatesController>().Copy(host.Fixture.TemplateId, new CopyOpticalTemplateRequest { Name = "Fakülte kopyası" }, default)),
        ["OpticalTemplatesController.SetDefault"] = async host =>
        {
            await AssignTemplateToOwnFacultyAsync(host);
            await host.ActAsync(() => host.Controller<OpticalTemplatesController>().SetDefault(host.Fixture.TemplateId, default));
        },
        ["OpticalTemplatesController.ClearDefault"] = async host =>
        {
            await AssignTemplateToOwnFacultyAsync(host);
            await host.Service<IOpticalTemplateService>().SetDefaultAsync(host.Fixture.TemplateId, default);
            await host.ActAsync(() => host.Controller<OpticalTemplatesController>().ClearDefault(host.Fixture.TemplateId, default));
        },
        ["OpticalTemplatesController.BindToExam"] = async host =>
        {
            var other = await host.Service<IOpticalTemplateService>().CreateAsync(TemplateRequest("Bağlanacak şablon"), default);
            var import = await host.Context.ExamImports.SingleAsync(item => item.ExamId == host.Fixture.ExamId);
            import.OpticalFileName = string.Empty;
            await host.Context.SaveChangesAsync();
            await host.ActAsync(() => host.Controller<OpticalTemplatesController>().BindToExam(host.Fixture.ExamId, new BindExamTemplateRequest { TemplateId = other.Id }, default));
        },
        ["OrganizationController.CreateAcademicYear"] = host => host.ActAsync(() => host.Controller<OrganizationController>().CreateAcademicYear(new CreateAcademicYearRequest { Name = "2027-2028", IsActive = false }, default)),
        ["OrganizationController.CreateTerm"] = host => host.ActAsync(() => host.Controller<OrganizationController>().CreateTerm(new CreateTermRequest { AcademicYearId = host.Fixture.AcademicYearId, Season = TermSeason.Spring }, default)),
        ["OrganizationController.ChangeTermStatus"] = host => host.ActAsync(() => host.Controller<OrganizationController>().ChangeTermStatus(host.Fixture.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed, ConfirmIncomplete = true }, default)),
        ["OrganizationController.CreateDepartment"] = host => host.ActAsync(() => host.Controller<OrganizationController>().CreateDepartment(host.Fixture.OwnFacultyId, new SaveDepartmentRequest { Name = "Yeni Bölüm" }, default)),
        ["OrganizationController.RenameDepartment"] = host => host.ActAsync(() => host.Controller<OrganizationController>().RenameDepartment(host.Fixture.OtherDepartmentId, new SaveDepartmentRequest { Name = "Yeni Ad" }, default)),
        ["OrganizationController.AssignDepartmentHead"] = host => host.ActAsync(() => host.Controller<OrganizationController>().AssignDepartmentHead(host.Fixture.OwnDepartmentId, new AssignRoleRequest { UserId = host.Fixture.NewcomerId }, default)),
        ["OrganizationController.RemoveDepartmentHead"] = host => host.ActAsync(() => host.Controller<OrganizationController>().RemoveDepartmentHead(host.Fixture.OwnDepartmentId, host.Fixture.SecondOwnHeadId, default)),
        ["OrganizationController.GrantDean"] = host => host.ActAsync(() => host.Controller<OrganizationController>().GrantDean(host.Fixture.OwnFacultyId, new AssignRoleRequest { UserId = host.Fixture.NewcomerId }, default)),
        ["OrganizationController.RevokeDean"] = host => host.ActAsync(() => host.Controller<OrganizationController>().RevokeDean(host.Fixture.OwnFacultyId, host.Fixture.UserId(AccessRole.DeanWithoutStaff), default)),
        ["SystemController.CreateAccount"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().CreateAccount(new CreateSystemAccountRequest { FirstName = "Yeni", LastName = "Dekan", Username = "yenidekan@sds.local", Role = SystemAccountRole.Dean, FacultyId = host.Fixture.OwnFacultyId }, default))),
        ["SystemController.ResetPassword"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().ResetPassword(host.Fixture.HeadBId, default))),
        ["SystemController.AssignDean"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().AssignDean(new AssignDeanRequest { UserId = host.Fixture.NewcomerId, FacultyId = host.Fixture.OwnFacultyId }, default))),
        ["SystemController.RemoveDean"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().RemoveDean(host.Fixture.UserId(AccessRole.DeanWithoutStaff), host.Fixture.OwnFacultyId, default))),
        ["SystemController.TestAi"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().TestAi(default))),
        ["SystemController.GrantSystemAdmin"] = host => host.AsThen(AccessRole.SystemAdmin, () => host.ActAsync(() => host.Controller<SystemController>().GrantSystemAdmin(host.Fixture.SecondNewcomerId, default)))
    };

    private static async Task AssignTemplateToOwnFacultyAsync(AuditScenarioHost host)
    {
        var template = await host.Context.OpticalTemplates.SingleAsync(item => item.Id == host.Fixture.TemplateId);
        template.FacultyId = host.Fixture.OwnFacultyId;
        await host.Context.SaveChangesAsync();
    }

    private static SaveOpticalTemplateRequest TemplateRequest(string name)
    {
        return new SaveOpticalTemplateRequest { Name = name, StudentNumberStart = 0, StudentNumberLength = 9, BookletTypeStart = 9, BookletTypeLength = 1, AnswersStart = 10, AnswersLength = 25 };
    }

    private static async Task<Guid> AddResetRequestAsync(AuditScenarioHost host)
    {
        var request = new PasswordResetRequest { Id = Guid.NewGuid(), UserId = host.Fixture.NewcomerId, Status = PasswordResetRequestStatus.Pending, RequestedAt = DateTime.UtcNow };
        host.Context.PasswordResetRequests.Add(request);
        await host.Context.SaveChangesAsync();
        return request.Id;
    }

    private static async Task<Guid> AddSuggestionAsync(AuditScenarioHost host)
    {
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
        var suggestion = new QuestionCancellationSuggestion { Id = Guid.NewGuid(), ExamId = host.Fixture.ExamId, SourceBookletCode = "A", SourceQuestionNumber = 1, TargetBookletCode = "B", TargetQuestionNumber = 1, Policy = QuestionCancellationPolicy.AwardFullPoints, Status = CancellationSuggestionStatus.Pending, CreatedAt = DateTime.UtcNow };
        host.Context.QuestionCancellationSuggestions.Add(suggestion);
        await host.Context.SaveChangesAsync();
        return suggestion.Id;
    }

    private static async Task ApproveBookletPapersAsync(AuditScenarioHost host)
    {
        await host.AddScoredExamAsync();
        await host.AddOpticalBookletRecordAsync("B");
        await host.Service<IAnswerKeyService>().UpdateAsync(host.Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BA")), default);
        var papers = host.Service<IQuestionPaperService>();
        foreach (var code in new[] { "A", "B" })
        {
            using var content = QuestionPaperFile().OpenReadStream();
            var upload = await papers.UploadAsync(host.Fixture.ExamId, content, "soru-kagidi.pdf", default, code);
            var question = new ApprovedQuestionInput
            {
                Number = 1,
                Text = "Bir sınıflandırma sorusu",
                Answer = "A",
                Options = new[] { "A", "B", "C", "D", "E" }.Select(label => new ApprovedOptionInput { Label = label, Text = "seçenek " + label }).ToList()
            };
            await papers.ApproveAsync(host.Fixture.ExamId, upload!.Paper.Id, new ApproveQuestionPaperRequest { Questions = new List<ApprovedQuestionInput> { question } }, default);
        }
    }

    private static IFormFile QuestionPaperFile()
    {
        var bytes = QuestionPaperFixtures.Read("soru-kagidi.pdf");
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "soru-kagidi.pdf");
    }
}
