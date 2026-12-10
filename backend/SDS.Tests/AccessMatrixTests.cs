// KK1: her erişim kontrollü servis için rol x okuma/yazma yetki matrisini açık beklenen sonuç tablosuyla doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using System.Reflection;
using SDS.Application.BookletMapping;
using SDS.Application.ExamCommentary;
using SDS.Application.AnswerKeys;
using SDS.Application.AssessmentPlans;
using SDS.Application.Bologna;
using SDS.Application.Catalog;
using SDS.Application.Coordinators;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.QuestionBank;
using SDS.Application.OpenEnded;
using SDS.Application.QuestionPapers;
using SDS.Application.Reports;
using SDS.Application.ReportSubmissions;
using SDS.Application.Organization;
using SDS.Application.Admin;
using SDS.Application.Audit;
using Microsoft.EntityFrameworkCore;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Ai;
using Microsoft.Extensions.Configuration;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;

namespace SDS.Tests;

public sealed class AccessMatrixTests
{
    // Sütun sırası AccessRole sırasıdır: Sorumlu, Yardımcı, Personel olmayan öğretim elemanı, Kendi bölüm başkanı,
    // Başka bölüm başkanı, Dekanlık (personel değil), Dekanlık + personel, Başka fakülte Dekanlığı, Rolsüz, Sistem Yöneticisi.
    // Y = yetkili (işlem kapıyı geçer), N = yetkisiz (null / 404 deseni veya UnauthorizedAccessException).
    private const string ReadCourse = "YYNYNYYNNN";
    private const string EditCourse = "YYNNNNYNNN";
    private const string ContentUntilSubmitted = "YYNNNNYNNN";
    private const string ManageStaff = "YNNNNNYNNN";
    private const string HeadOnlyOwnDepartment = "NNNYNNNNNN";
    private const string ManagementOnlyScope = "NNNYNYYNNN";
    private const string AnyManagementRole = "NNNYYYYYNN";
    private const string DeanOnlyOwnFaculty = "NNNNNYYNNN";
    private const string AnyDean = "NNNNNYYYNN";
    private const string SystemAdminOnly = "NNNNNNNNNY";
    private const string EveryAuthenticatedUser = "YYYYYYYYYY";

    // Rapor bölüm başkanlığına gönderilmeden yönetim bu uç noktaları okuyamaz; gönderilince ReadCourse tablosu geçerlidir.
    private static readonly HashSet<(string Service, string Kind)> SubmissionGated =
    [
        ("StudentDataImportService", "Okuma"),
        ("ExamReportInfoService", "Okuma"),
        ("StudentMatchingService", "Okuma"),
        ("GradeService", "Okuma"),
        ("OpenEndedService", "Okuma"),
        ("OpenEndedService", "Soru puanı okuma"),
        ("OpenEndedService", "Soru puanı şablonu"),
        ("AnalysisService", "Okuma"),
        ("TermAnalysisService", "Okuma"),
        ("AnalysisService", "Rapor indirme"),
        ("GradeService", "Not listesi indirme"),
        ("TermAnalysisService", "Rapor indirme"),
        ("CourseReportService", "Okuma"),
        ("CourseReportService", "Çıktı raporu indirme"),
        ("CourseReportService", "Örnek kâğıt indirme"),
        ("ExamCommentaryService", "Değerlendirme okuma"),
        ("TermCommentaryService", "Dönem değerlendirmesi okuma"),
        ("CourseFileService", "Okuma"),
        ("CourseFileService", "Dosya indirme")
    ];

    private static readonly IReadOnlyList<Probe> Probes =
    [
        Probe.Of("ExamService", "Okuma", ReadCourse, (f, r) => Rig.Exams(f, r).GetCourseExamsAsync(f.CourseId, default)),
        Probe.Of("ExamService", "Yazma", EditCourse, (f, r) => Rig.Exams(f, r).CreateExamAsync(f.CourseId, new CreateExamRequest { ExamType = ExamType.Final, EvaluationType = EvaluationType.MultipleChoice, OpticalTemplateId = f.TemplateId }, default)),
        Probe.Of("OpticalFormService", "Okuma", ReadCourse, (f, r) => Rig.OpticalForms(f, r).GenerateForExamAsync(f.ExamId, 25, false, default)),
        Probe.Of("AnswerKeyService", "Okuma", ReadCourse, (f, r) => Rig.AnswerKeys(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("AnswerKeyService", "Yazma", EditCourse, (f, r) => Rig.AnswerKeys(f, r).UpdateAsync(f.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default)),
        Probe.Of("AnswerKeyService", "Sürüm geçmişi", ReadCourse, (f, r) => Rig.AnswerKeys(f, r).GetVersionsAsync(f.ExamId, default)),
        Probe.Of("CancellationSuggestionService", "Okuma", ReadCourse, (f, r) => Rig.Suggestions(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("CancellationSuggestionService", "Yazma", EditCourse, (f, r) => Rig.Suggestions(f, r).RejectAsync(f.ExamId, Guid.NewGuid(), default)),
        Probe.Of("StudentDataImportService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.Imports(f, r).GetPreviewAsync(f.ExamId, default)),
        Probe.Of("StudentDataImportService", "Yazma", EditCourse, async (f, r) => await Rig.Imports(f, r).RemoveAsync(f.ExamId, "optical", null, default)),
        Probe.Of("StudentMatchingService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.Matching(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("StudentMatchingService", "Yazma", EditCourse, (f, r) => Rig.Matching(f, r).ConfirmAsync(f.ExamId, default)),
        Probe.Of("GradeService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.Grades(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("GradeService", "Yazma", EditCourse, (f, r) => Rig.Grades(f, r).UpdateAsync(f.ExamId, Guid.NewGuid(), new UpdateGradeRequest { AdjustedScore = 50, Reason = "Test gerekçesi" }, default)),
        Probe.Of("LearningOutcomeService", "Okuma", ReadCourse, (f, r) => Rig.Outcomes(f, r).GetCourseOutcomesAsync(f.CourseId, default)),
        Probe.Of("LearningOutcomeService", "Yazma", EditCourse, (f, r) => Rig.Outcomes(f, r).CreateOutcomeAsync(f.CourseId, new CreateLearningOutcomeRequest { Description = "Çıktı" }, default)),
        Probe.Of("CatalogService", "Okuma", HeadOnlyOwnDepartment, (f, r) => Rig.Catalog(f, r).GetDepartmentCoursesAsync(f.OwnDepartmentId, default)),
        Probe.Of("CatalogService", "Katalog dersi ayrıntısı", HeadOnlyOwnDepartment, async (f, r) =>
        {
            var catalogCourseId = await f.Context.Courses.Where(item => item.Id == f.CourseId).Select(item => item.CatalogCourseId).SingleAsync();
            return await Rig.Catalog(f, r).GetCourseAsync(catalogCourseId, default);
        }),
        Probe.Of("CatalogService", "Ders çıktı seti", ReadCourse, (f, r) => Rig.Catalog(f, r).GetOutcomeSetAsync(f.CourseId, default)),
        Probe.Of("CatalogService", "Yazma", ManageStaff, (f, r) => Rig.Catalog(f, r).ChangeOutcomeSetAsync(f.CourseId, new ChangeOutcomeSetRequest { VersionId = Guid.NewGuid(), Confirm = true }, default)),
        Probe.Of("BolognaImportService", "Canlı önizleme", HeadOnlyOwnDepartment, (f, r) => Rig.Bologna(f, r).PreviewFromBolognaAsync(f.OwnDepartmentId, default)),
        Probe.Of("BolognaImportService", "Dosya önizleme", HeadOnlyOwnDepartment, (f, r) => Rig.Bologna(f, r).PreviewFromFileAsync(f.OwnDepartmentId, BolognaFixtures.Open("v1.json"), "v1.json", default)),
        Probe.Of("BolognaImportService", "Yazma", HeadOnlyOwnDepartment, (f, r) => Rig.Bologna(f, r).ApplyAsync(f.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = Guid.NewGuid(), CourseCodes = ["3301151"] }, default)),
        Probe.Of("OpenEndedService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.OpenEnded(f, r).GetSettingsAsync(f.ExamId, default)),
        Probe.Of("OpenEndedService", "Yazma", EditCourse, (f, r) => Rig.OpenEnded(f, r).SaveSettingsAsync(f.ExamId, new SaveOpenEndedSettingsRequest { QuestionCount = 3, MaximumScore = 100 }, default)),
        Probe.Of("OpenEndedService", "Soru puanı okuma", ContentUntilSubmitted, (f, r) => Rig.OpenEnded(f, r).GetQuestionScoresAsync(f.ExamId, default)),
        Probe.Of("OpenEndedService", "Soru puanı şablonu", ContentUntilSubmitted, (f, r) => Rig.OpenEnded(f, r).GetQuestionScoreTemplateAsync(f.ExamId, default)),
        Probe.Of("OpenEndedService", "Soru puanı yazma", EditCourse, (f, r) => Rig.OpenEnded(f, r).SaveQuestionScoresAsync(f.ExamId, new SaveQuestionScoresRequest { Reason = "Test gerekçesi", Students = [] }, default)),
        Probe.Of("QuestionPaperService", "Okuma", ReadCourse, (f, r) => Rig.QuestionPapers(f, r).ListAsync(f.ExamId, default)),
        Probe.Of("QuestionPaperService", "Yazma", EditCourse, (f, r) => Rig.QuestionPapers(f, r).UploadAsync(f.ExamId, new MemoryStream(), "soru.pdf", default)),
        Probe.Of("QuestionPaperService", "İndirme", ReadCourse, async (f, r) => await Rig.QuestionPapers(f, r).DownloadAsync(f.ExamId, await AddQuestionPaperAsync(f), default)),
        Probe.Of("QuestionPaperService", "Önizleme", ReadCourse, async (f, r) => await Rig.QuestionPapers(f, r).PreviewAsync(f.ExamId, await AddQuestionPaperAsync(f), default)),
        Probe.Of("QuestionPaperAiService", "Yapay zekâ ayrıştırma", EditCourse, async (f, r) => await Rig.QuestionPapersAi(f, r).ParseAsync(f.ExamId, await AddQuestionPaperAsync(f), default)),
        Probe.Of("QuestionPaperService", "Onay", EditCourse, async (f, r) => await Rig.QuestionPapers(f, r).ApproveAsync(f.ExamId, await AddQuestionPaperAsync(f), new ApproveQuestionPaperRequest(), default)),
        Probe.Of("AnalysisService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.Analysis(f, r).GetAsync(f.ExamId, null, default)),
        Probe.Of("TermAnalysisService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.TermAnalysis(f, r).GetAsync(f.CourseId, default)),
        Probe.Of("ExamReportInfoService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.ReportInfo(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("ExamReportInfoService", "Yazma", EditCourse, (f, r) => Rig.ReportInfo(f, r).SaveAsync(f.ExamId, new SaveExamReportInfoRequest { EvaluationNote = "Değerlendirme" }, default)),
        Probe.Of("AnalysisService", "Rapor indirme", ContentUntilSubmitted, (f, r) => Rig.Analysis(f, r).ExportAsync(f.ExamId, ReportFormat.Pdf, default)),
        Probe.Of("GradeService", "Not listesi indirme", ContentUntilSubmitted, (f, r) => Rig.Grades(f, r).ExportAsync(f.ExamId, ReportFormat.Docx, default)),
        Probe.Of("TermAnalysisService", "Rapor indirme", ContentUntilSubmitted, (f, r) => Rig.TermAnalysis(f, r).ExportAsync(f.CourseId, ReportFormat.Pdf, default)),
        Probe.Of("TermComparisonService", "Okuma", ReadCourse, async (f, r) => await Rig.Comparison(f, r).GetAsync(await CatalogCourseIdAsync(f), default)),
        Probe.Of("TermComparisonService", "Rapor indirme", ReadCourse, async (f, r) => await Rig.Comparison(f, r).ExportAsync(await CatalogCourseIdAsync(f), ReportFormat.Pdf, default)),
        Probe.Of("QuestionBankService", "Okuma", ReadCourse, async (f, r) => await Rig.QuestionBank(f, r).GetAsync(new QuestionBankQuery { CatalogCourseId = await CatalogCourseIdAsync(f) }, default)),
        Probe.Of("QuestionBankService", "Liste", ReadCourse, async (f, r) =>
        {
            var exam = await f.Context.Exams.SingleAsync(item => item.Id == f.ExamId);
            exam.Status = ExamStatus.Completed;
            await f.Context.SaveChangesAsync();
            var catalogCourseId = await CatalogCourseIdAsync(f);
            var response = await Rig.QuestionBank(f, r).GetAsync(new QuestionBankQuery(), default);
            return response!.Courses.Any(item => item.CatalogCourseId == catalogCourseId) ? new object() : null;
        }),
        Probe.Of("CourseReportService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.CourseReports(f, r).GetStudentsAsync(f.CourseId, default)),
        Probe.Of("CourseReportService", "Çıktı raporu indirme", ContentUntilSubmitted, (f, r) => Rig.CourseReports(f, r).ExportOutcomesAsync(f.CourseId, ReportFormat.Pdf, default)),
        Probe.Of("CourseReportService", "Örnek kâğıt indirme", ContentUntilSubmitted, (f, r) => Rig.CourseReports(f, r).ExportSamplePapersAsync(f.ExamId, ReportFormat.Xlsx, true, SamplePaperSelector.DefaultPerGroup, default)),
        Probe.Of("ManagementReportService", "Bölüm raporu", ManagementOnlyScope, (f, r) => Rig.ManagementReports(f, r).ExportDepartmentAsync(f.OwnDepartmentId, f.TermId, ReportFormat.Xlsx, default)),
        Probe.Of("DepartmentEvaluationService", "Bölüm dönem değerlendirmesi", ManagementOnlyScope, (f, r) => Rig.DepartmentEvaluations(f, r).GetAsync(f.OwnDepartmentId, f.TermId, default)),
        Probe.Of("OutcomeSuggestionService", "Öneri durumu", EditCourse, (f, r) => Rig.OutcomeSuggestions(f, r).GetStatusAsync(f.ExamId, default)),
        Probe.Of("BookletMappingSuggestionService", "Eşleme önerisi reddi", EditCourse, (f, r) => Rig.BookletSuggestions(f, r).RejectAsync(f.ExamId, new RejectBookletSuggestionsRequest { BookletCode = "B" }, default)),
        Probe.Of("ExamCommentaryService", "Değerlendirme okuma", ContentUntilSubmitted, (f, r) => Rig.ExamCommentaries(f, r).GetAsync(f.ExamId, default)),
        Probe.Of("ExamCommentaryService", "Değerlendirme taslağı", EditCourse, (f, r) => Rig.ExamCommentaries(f, r).DraftAsync(f.ExamId, default)),
        Probe.Of("ExamCommentaryService", "Değerlendirme kaydı", EditCourse, (f, r) => Rig.ExamCommentaries(f, r).SaveAsync(f.ExamId, new SaveCommentaryRequest { Text = "Metin." }, default)),
        Probe.Of("TermCommentaryService", "Dönem değerlendirmesi okuma", ContentUntilSubmitted, (f, r) => Rig.TermCommentaries(f, r).GetAsync(f.CourseId, default)),
        Probe.Of("TermCommentaryService", "Dönem değerlendirmesi taslağı", EditCourse, (f, r) => Rig.TermCommentaries(f, r).DraftAsync(f.CourseId, default)),
        Probe.Of("TermCommentaryService", "Dönem değerlendirmesi kaydı", EditCourse, (f, r) => Rig.TermCommentaries(f, r).SaveAsync(f.CourseId, new SaveCommentaryRequest { Text = "Metin." }, default)),
        Probe.Of("ManagementReportService", "Fakülte raporu", DeanOnlyOwnFaculty, (f, r) => Rig.ManagementReports(f, r).ExportFacultyAsync(f.OwnFacultyId, f.TermId, ReportFormat.Xlsx, default)),
        Probe.Of("CourseFileService", "Okuma", ContentUntilSubmitted, (f, r) => Rig.CourseFiles(f, r).GetEvaluationAsync(f.CourseId, default)),
        Probe.Of("CourseFileService", "Yazma", EditCourse, (f, r) => Rig.CourseFiles(f, r).SaveEvaluationAsync(f.CourseId, new SaveCourseEvaluationRequest { Measures = "Önlem" }, default)),
        Probe.Of("CourseFileService", "Dosya indirme", ContentUntilSubmitted, (f, r) => Rig.CourseFiles(f, r).ExportAsync(f.CourseId, ReportFormat.Pdf, true, default)),
        Probe.Of("OpticalTemplateService", "Yazma", EditCourse, (f, r) => Rig.Templates(f, r).BindToExamAsync(f.ExamId, f.TemplateId, default)),
        Probe.Of("OpticalTemplateService", "Kopyalama", AnyDean, (f, r) => Rig.Templates(f, r).CopyAsync(f.TemplateId, new CopyOpticalTemplateRequest { Name = "Fakülte kopyası" }, default)),
        Probe.Of("OpticalTemplateService", "Sürüm geçmişi", "YYYYYYYYYY", (f, r) => Rig.Templates(f, r).GetVersionsAsync(f.TemplateId, default)),
        Probe.Of("OpticalTemplateService", "Yönetim", AnyDean, (f, r) => Rig.Templates(f, r).SetDefaultAsync(f.TemplateId, default)),
        Probe.Of("OpticalTemplateService", "Sistem varsayılanına dönme", DeanOnlyOwnFaculty, async (f, r) =>
        {
            var template = await f.Context.OpticalTemplates.SingleAsync(item => item.Id == f.TemplateId);
            template.FacultyId = f.OwnFacultyId;
            template.IsDefault = true;
            await f.Context.SaveChangesAsync();
            return await Rig.Templates(f, r).ClearDefaultAsync(f.TemplateId, default);
        }),
        Probe.Of("CourseService", "Okuma", ReadCourse, (f, r) => Rig.Courses(f, r).GetCourseAsync(f.CourseId, default)),
        Probe.Of("CourseService", "Liste", ReadCourse, async (f, r) => (await Rig.Courses(f, r).GetCoursesAsync(default)).Any(item => item.Id == f.CourseId) ? new object() : null),
        Probe.Of("CourseService", "Yazma", HeadOnlyOwnDepartment, (f, r) => Rig.Courses(f, r).UpdateCourseAsync(f.CourseId, new UpdateCourseRequest { Code = "ERS101", Name = "Yeni ad", AcademicYearId = f.AcademicYearId }, default)),
        Probe.Of("CourseService", "Oluşturma", HeadOnlyOwnDepartment, (f, r) => Rig.Courses(f, r).CreateCourseAsync(TestCatalog.OpenRequest(f.Context, f.OwnDepartmentId, f.TermId, "YENI" + Guid.NewGuid().ToString("N")[..6]), default)),
        Probe.Of("CourseService", "Toplu açma", HeadOnlyOwnDepartment, (f, r) => Rig.Courses(f, r).OpenTermCoursesAsync(new OpenTermCoursesRequest { DepartmentId = f.OwnDepartmentId, TermId = f.TermId }, default)),
        Probe.Of("CoordinatorAccountService", "Okuma", ManagementOnlyScope, (f, r) => Rig.Coordinators(f, r).GetMissingAsync(f.OwnDepartmentId, default)),
        Probe.Of("CoordinatorAccountService", "Yazma", ManagementOnlyScope, (f, r) => Rig.Coordinators(f, r).CreateAccountsAsync(f.OwnDepartmentId, new CreateCoordinatorAccountsRequest { Usernames = ["kurgu.ornekoglu@sds.local"] }, default)),
        Probe.Of("CourseService", "Personel atama", HeadOnlyOwnDepartment, async (f, r) => await Rig.Courses(f, r).AssignInstructorAsync(f.CourseId, new AssignInstructorRequest(f.SecondNewcomerId), default) ? new object() : null),
        Probe.Of("CourseService", "Personel listesi", ReadCourse, (f, r) => Rig.Courses(f, r).GetStaffAsync(f.CourseId, default)),
        Probe.Of("CourseService", "Değerlendirme planı okuma", ReadCourse, (f, r) => Rig.Courses(f, r).GetAssessmentPlanAsync(f.CourseId, default)),
        Probe.Of("CourseService", "Değerlendirme planı yazma", ManageStaff, (f, r) => Rig.Courses(f, r).SaveAssessmentPlanAsync(f.CourseId, new SaveAssessmentPlanRequest { MidtermWeight = 40, FinalWeight = 60, Reason = "Test gerekçesi" }, default)),
        Probe.Of("CourseService", "Aday arama", ManageStaff, (f, r) => Rig.Courses(f, r).SearchAssistantCandidatesAsync(f.CourseId, "yeni", default)),
        Probe.Of("CourseService", "Yardımcı atama", ManageStaff, async (f, r) => await Rig.Courses(f, r).AddAssistantAsync(f.CourseId, new AddAssistantRequest(f.SecondNewcomerId), default) ? new object() : null),
        Probe.Of("CourseService", "Yardımcı kaldırma", ManageStaff, async (f, r) => await Rig.Courses(f, r).RemoveAssistantAsync(f.CourseId, f.NewcomerId, default) ? new object() : null),
        Probe.Of("OrganizationService", "Yönetim", DeanOnlyOwnFaculty, (f, r) => Rig.Organization(f, r).CreateDepartmentAsync(f.OwnFacultyId, new SaveDepartmentRequest { Name = "Yeni Bölüm" }, default)),
        Probe.Of("OrganizationService", "Bölüm yeniden adlandırma", DeanOnlyOwnFaculty, (f, r) => Rig.Organization(f, r).RenameDepartmentAsync(f.OtherDepartmentId, new SaveDepartmentRequest { Name = "Yeni Ad" }, default)),
        Probe.Of("OrganizationService", "Dönem durumu", DeanOnlyOwnFaculty, (f, r) => Rig.Organization(f, r).ChangeTermStatusAsync(f.TermId, new ChangeTermStatusRequest { Status = TermStatus.Closed }, default)),
        Probe.Of("AdminService", "Kullanıcı oluşturma", ManagementOnlyScope, (f, r) => Rig.Admin(f, r).CreateUserAsync(new CreateManagedUserRequest { FirstName = "Yeni", LastName = "Kişi", Username = Guid.NewGuid().ToString("N")[..8] + "@sds.local", Role = UserRole.Instructor, DepartmentId = f.OwnDepartmentId }, default)),
        Probe.Of("AdminService", "Başkan hesabı yönetimi", DeanOnlyOwnFaculty, async (f, r) => await Rig.Admin(f, r).UpdateUserAsync(f.HeadBId, new UpdateManagedUserRequest { FirstName = "Güncel", LastName = "Kişi", Username = "basb@sds.local", Role = UserRole.Admin, DepartmentId = null, IsActive = true }, default)),
        Probe.Of("AdminService", "Okuma", ManagementOnlyScope, async (f, r) => (await Rig.Admin(f, r).GetUserCoursesAsync(f.NewcomerId, default)).Any(item => item.Id == f.CourseId) ? new object() : null),
        Probe.Of("AdminService", "Not kuralı sürümleri", AnyDean, (f, r) => Rig.Admin(f, r).GetGradingPolicyVersionsAsync(null, default)),
        Probe.Of("AdminService", "Not kuralı sürümleme", DeanOnlyOwnFaculty, (f, r) => Rig.Admin(f, r).UpdateGradingPolicyAsync(new UpdateGradingPolicyRequest { AaMinimum = 90, BaMinimum = 80, BbMinimum = 75, CbMinimum = 65, CcMinimum = 60, DcMinimum = 50, MidtermWeight = 40, FinalWeight = 60, MakeUpWeight = 60, FacultyId = f.OwnFacultyId, Reason = "Test gerekçesi" }, default)),
        Probe.Of("AdminService", "Yönetim", AnyManagementRole, (f, r) => Rig.Admin(f, r).GetUsersAsync(null, default)),
        Probe.Of("AdminService", "Personel atama", HeadOnlyOwnDepartment, async (f, r) => await Rig.Admin(f, r).AssignCourseAsync(f.SecondNewcomerId, f.CourseId, default) ? new object() : null),
        Probe.Of("AuditQueryService", "Okuma", EveryAuthenticatedUser, (f, r) => Rig.AuditQuery(f, r).GetAsync(new AuditEntryQuery(), default)),
        Probe.Of("AuditQueryService", "Geri alma", ManagementOnlyScope, async (f, r) =>
        {
            var entry = new AuditEntry { Id = Guid.NewGuid(), Action = AuditActions.GradeAdjusted, TargetType = "GradeAdjustment", TargetId = Guid.NewGuid(), CourseId = f.CourseId, FacultyId = f.OwnFacultyId, CreatedAt = DateTime.UtcNow };
            f.Context.AuditEntries.Add(entry);
            await f.Context.SaveChangesAsync();
            return await Rig.AuditQuery(f, r).UndoAsync(entry.Id, new UndoAuditEntryRequest { Reason = "Test gerekçesi" }, default);
        }),
        Probe.Of("SystemAdminService", "Kullanıcı listesi", SystemAdminOnly, (f, r) => Rig.SystemAdmin(f, r).GetUsersAsync(default)),
        Probe.Of("SystemAdminService", "Teknik ayarlar", SystemAdminOnly, (f, r) => Rig.SystemAdmin(f, r).GetTechnicalSettingsAsync(default)),
        Probe.Of("SystemAdminService", "Bağlantı testi", SystemAdminOnly, (f, r) => Rig.SystemAdmin(f, r).TestAiConnectionAsync(default)),
        Probe.Of("SystemAdminService", "Hesap oluşturma", SystemAdminOnly, (f, r) => Rig.SystemAdmin(f, r).CreateAccountAsync(new SDS.Application.SystemAdministration.CreateSystemAccountRequest { FirstName = "Yeni", LastName = "Dekan", Username = Guid.NewGuid().ToString("N")[..8] + "@sds.local", Role = SDS.Application.SystemAdministration.SystemAccountRole.Dean, FacultyId = f.OwnFacultyId }, default)),
        Probe.Of("SystemAdminService", "Dekan ataması", SystemAdminOnly, async (f, r) => await Rig.SystemAdmin(f, r).AssignDeanAsync(new SDS.Application.SystemAdministration.AssignDeanRequest { UserId = f.NewcomerId, FacultyId = f.OwnFacultyId }, default) ? new object() : null),
        Probe.Of("SystemAdminService", "Şifre sıfırlama", SystemAdminOnly, (f, r) => Rig.SystemAdmin(f, r).ResetPasswordAsync(f.HeadBId, default)),
        Probe.Of("CourseReportSubmissionService", "Durum okuma", ReadCourse, (f, r) => Rig.ReportSubmissions(f, r).GetAsync(f.CourseId, default)),
        Probe.Of("CourseReportSubmissionService", "Gönderme", ManageStaff, (f, r) => Rig.ReportSubmissions(f, r).SubmitAsync(f.CourseId, default)),
        Probe.Of("CourseReportSubmissionService", "Geri çekme", ManageStaff, (f, r) => Rig.ReportSubmissions(f, r).WithdrawAsync(f.CourseId, default)),
        Probe.Of("CourseReportSubmissionService", "Revizyon isteme", HeadOnlyOwnDepartment, (f, r) => Rig.ReportSubmissions(f, r).RequestRevisionAsync(f.CourseId, new RequestReportRevisionRequest { Note = "Eksik açıklama" }, default)),
        Probe.Of("CourseReportSubmissionService", "Kabul", HeadOnlyOwnDepartment, (f, r) => Rig.ReportSubmissions(f, r).AcceptAsync(f.CourseId, default)),
        Probe.Of("CourseReportSubmissionService", "İnceleme bekleyen sayı", EveryAuthenticatedUser, (f, r) => Rig.ReportSubmissions(f, r).GetPendingReviewCountAsync(default)),
        Probe.Of("AdminService", "Personel kaldırma", HeadOnlyOwnDepartment, async (f, r) => await Rig.Admin(f, r).RemoveCourseAsync(f.NewcomerId, f.CourseId, default) ? new object() : null)
    ];

    private static Task<Guid> CatalogCourseIdAsync(AccessFixture fixture)
    {
        return fixture.Context.Courses.Where(item => item.Id == fixture.CourseId).Select(item => item.CatalogCourseId).SingleAsync();
    }

    private static async Task<Guid> AddQuestionPaperAsync(AccessFixture fixture)
    {
        var paper = new QuestionPaperVersion { Id = Guid.NewGuid(), ExamId = fixture.ExamId, VersionNo = 1, FileName = "soru.pdf", Format = QuestionPaperFormat.Pdf, SizeBytes = 1, Content = [1], IsParseable = true, UploadedAt = DateTime.UtcNow };
        fixture.Context.QuestionPaperVersions.Add(paper);
        await fixture.Context.SaveChangesAsync();
        return paper.Id;
    }

    public static IEnumerable<object[]> MatrixCases()
    {
        for (var index = 0; index < Probes.Count; index++)
        {
            foreach (var role in Enum.GetValues<AccessRole>()) yield return [index, role];
        }
    }

    [Theory]
    [MemberData(nameof(MatrixCases))]
    public async Task KK1_AccessMatrix_ServiceCallMatchesExpectedTable(int probeIndex, AccessRole role)
    {
        var probe = Probes[probeIndex];
        await using var fixture = await AccessFixture.CreateAsync();
        var expectedAllowed = probe.Expected[(int)role] == 'Y';

        var allowed = await probe.RunAsync(fixture, role);

        Assert.True(expectedAllowed == allowed, $"{probe.Service}.{probe.Kind} / {role}: beklenen {(expectedAllowed ? "yetkili" : "yetkisiz")}, gerçekleşen {(allowed ? "yetkili" : "yetkisiz")}.");
    }

    public static IEnumerable<object[]> SubmittedCases()
    {
        for (var index = 0; index < Probes.Count; index++)
        {
            if (!SubmissionGated.Contains((Probes[index].Service, Probes[index].Kind))) continue;
            foreach (var role in Enum.GetValues<AccessRole>()) yield return [index, role];
        }
    }

    [Theory]
    [MemberData(nameof(SubmittedCases))]
    public async Task M11_AccessMatrix_SubmittedReportOpensContentToManagement(int probeIndex, AccessRole role)
    {
        var probe = Probes[probeIndex];
        await using var fixture = await AccessFixture.CreateAsync();
        await fixture.SubmitReportAsync();
        var expectedAllowed = ReadCourse[(int)role] == 'Y';

        var allowed = await probe.RunAsync(fixture, role);

        Assert.True(expectedAllowed == allowed, $"{probe.Service}.{probe.Kind} / {role}: gönderilmiş raporda beklenen {(expectedAllowed ? "yetkili" : "yetkisiz")}, gerçekleşen {(allowed ? "yetkili" : "yetkisiz")}.");
    }

    [Fact]
    public void KK1_EveryAccessControlledServiceIsInMatrix()
    {
        var infrastructure = typeof(AccessPolicy).Assembly;
        var controlled = infrastructure.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && type.Namespace == "SDS.Infrastructure.Services" && type != typeof(AccessPolicy))
            .Where(type => type.GetConstructors().Any(ctor => ctor.GetParameters().Any(parameter => parameter.ParameterType == typeof(IAccessPolicy))))
            .Select(type => type.Name)
            .ToList();

        var covered = Probes.Select(item => item.Service).ToHashSet();

        Assert.Equal(34, controlled.Count);
        Assert.Empty(controlled.Where(name => !covered.Contains(name)));
    }

    [Fact]
    public void KK1_EveryMatrixRowDefinesAllRoles()
    {
        foreach (var probe in Probes) Assert.Equal(Enum.GetValues<AccessRole>().Length, probe.Expected.Length);
        foreach (var service in Probes.GroupBy(item => item.Service)) Assert.True(service.Any(), service.Key);
        foreach (var name in new[] { "Okuma", "Yazma" }) Assert.True(Probes.Any(item => item.Kind == name));
    }

    private sealed record Probe(string Service, string Kind, string Expected, Func<AccessFixture, AccessRole, Task<object?>> Call)
    {
        public static Probe Of<T>(string service, string kind, string expected, Func<AccessFixture, AccessRole, Task<T>> call)
        {
            return new Probe(service, kind, expected, async (fixture, role) => await call(fixture, role));
        }

        public async Task<bool> RunAsync(AccessFixture fixture, AccessRole role)
        {
            try
            {
                return await Call(fixture, role) is not null;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (KeyNotFoundException exception) when (exception.Message.Contains("erişim yetkiniz yok"))
            {
                return false;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException)
            {
                return true;
            }
        }
    }

    private static class Rig
    {
        public static CourseReportSubmissionService ReportSubmissions(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static ExamService Exams(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static OpticalFormService OpticalForms(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static AnswerKeyService AnswerKeys(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static GradeService Grades(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static CancellationSuggestionService Suggestions(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), Grades(f, r), new AuditLog(f.Context, f.User(r)));

        public static StudentDataImportService Imports(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new OpticalFileParser(), new ClassListParser(), new AuditLog(f.Context, f.User(r)));

        public static StudentMatchingService Matching(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static LearningOutcomeService Outcomes(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static CatalogService Catalog(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static BolognaImportService Bologna(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)), new FakeLiveBolognaSource(), new BolognaOptions { DepartmentName = InstitutionDefaults.DepartmentName });

        public static CoordinatorAccountService Coordinators(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)), new TemporaryPasswordFile(new CredentialOptions()), new CredentialOptions());

        public static OpenEndedService OpenEnded(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), Grades(f, r), new AuditLog(f.Context, f.User(r)));

        public static QuestionPaperAiService QuestionPapersAi(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), f.User(r), new FakeAiClient(), new AiQuestionPaperParser(new FakeAiClient()), new AuditLog(f.Context, f.User(r)));

        public static QuestionPaperService QuestionPapers(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), f.User(r), new QuestionPaperParser(), new AuditLog(f.Context, f.User(r)));

        public static AnalysisService Analysis(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static ExamReportInfoService ReportInfo(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static TermAnalysisService TermAnalysis(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static TermComparisonService Comparison(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static QuestionBankService QuestionBank(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static CourseReportService CourseReports(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));

        public static CourseFileService CourseFiles(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static ManagementReportService ManagementReports(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r));
        public static BookletMappingSuggestionService BookletSuggestions(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new FakeAiClient(), new LearningOutcomeService(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r))), new AuditLog(f.Context, f.User(r)));
        public static OutcomeSuggestionService OutcomeSuggestions(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new FakeAiClient(), new QuestionPaperParser(), new LearningOutcomeService(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r))), new AuditLog(f.Context, f.User(r)));
        public static ExamCommentaryService ExamCommentaries(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), f.User(r), new FakeAiClient(), new AnalysisService(f.Context, f.Policy(r)), new CommentaryDraftStore(), new AuditLog(f.Context, f.User(r)));
        public static TermCommentaryService TermCommentaries(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), f.User(r), new FakeAiClient(), new TermAnalysisService(f.Context, f.Policy(r)), new TermComparisonService(f.Context, f.Policy(r)), new CommentaryDraftStore(), new AuditLog(f.Context, f.User(r)));
        public static DepartmentEvaluationService DepartmentEvaluations(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static OpticalTemplateService Templates(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static CourseService Courses(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static OrganizationService Organization(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));

        public static AuditQueryService AuditQuery(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), Grades(f, r), new AuditLog(f.Context, f.User(r)));

        public static SystemAdminService SystemAdmin(AccessFixture f, AccessRole r) => new(f.Context, f.Policy(r), new AuditLog(f.Context, f.User(r)), new FakeAiClient(), GeminiSettings.From(new ConfigurationBuilder().Build()));

        public static AdminService Admin(AccessFixture f, AccessRole r) => new(f.Context, f.User(r), f.Policy(r), new AuditLog(f.Context, f.User(r)));
    }
}
