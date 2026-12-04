// Değerlendirme planı testleri için bileşen sınavı, proje notu ve plan isteği kuran yardımcıları sağlar.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.AssessmentPlans;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;

namespace SDS.Tests;

internal sealed record Entry(string Number, decimal? Score, GradeStatus Status = GradeStatus.Graded)
{
    public static Entry Absent(string number) => new(number, null, GradeStatus.Absent);

    public static Entry NotEntered(string number) => new(number, null, GradeStatus.NotEntered);
}

internal static class AssessmentPlanFixture
{
    public static CourseService Courses(TermPolicyFixture setup)
    {
        return new CourseService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), new AuditLog(setup.Context, setup.Dean));
    }

    public static SaveAssessmentPlanRequest Plan(
        decimal midterm = 0,
        decimal final = 0,
        decimal project = 0,
        decimal homework = 0,
        decimal practice = 0,
        decimal quiz = 0,
        ComponentCombineRule combine = ComponentCombineRule.Average,
        PlanMakeUpRule makeUp = PlanMakeUpRule.FacultyRule)
    {
        return new SaveAssessmentPlanRequest
        {
            MidtermWeight = midterm,
            FinalWeight = final,
            ProjectWeight = project,
            HomeworkWeight = homework,
            PracticeWeight = practice,
            QuizWeight = quiz,
            CombineRule = combine,
            MakeUpRule = makeUp,
            Reason = "Ders izlencesi"
        };
    }

    public static async Task SavePlanAsync(TermPolicyFixture setup, SaveAssessmentPlanRequest request)
    {
        await Courses(setup).SaveAssessmentPlanAsync(setup.CourseId, request, default);
    }

    public static async Task<Guid> AddExamAsync(TermPolicyFixture setup, ExamType type, ExamStatus status, int minutes, params Entry[] entries)
    {
        var versionId = await setup.Context.OpticalTemplateVersions.Select(item => item.Id).FirstAsync();
        var exam = new Exam { Id = Guid.NewGuid(), CourseId = setup.CourseId, OpticalTemplateVersionId = versionId, ExamType = type, EvaluationType = EvaluationType.MultipleChoice, Status = status, CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(minutes) };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        var row = 1;
        foreach (var entry in entries)
        {
            var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = entry.Number, FirstName = "Öğrenci", LastName = entry.Number, SourceFileName = "sinif.xlsx", RowNumber = ++row };
            import.ImportedStudents.Add(student);
            setup.Context.ExamResults.Add(new ExamResult { Id = Guid.NewGuid(), ExamId = exam.Id, ImportedStudentId = student.Id, RawScore = entry.Score, ScaledScore = entry.Score, AdjustedScore = entry.Score, Status = entry.Status, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        }
        setup.Context.AddRange(exam, import);
        await setup.Context.SaveChangesAsync();
        return exam.Id;
    }

    public static async Task AddProjectGradeAsync(TermPolicyFixture setup, Guid examId, string number, decimal score, int importedMinutes)
    {
        var studentId = await setup.Context.ImportedStudents.Where(item => item.ExamImport.ExamId == examId && item.StudentNumber == number).Select(item => item.Id).SingleAsync();
        setup.Context.ProjectGradeImports.Add(new ProjectGradeImport { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = studentId, ProjectScore = score, SourceFileName = "proje.xlsx", RowNumber = 2, ImportedAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(importedMinutes) });
        await setup.Context.SaveChangesAsync();
    }

    public static async Task<TermStudentResponse> StudentAsync(TermPolicyFixture setup, string number)
    {
        var report = await setup.TermReport.GetAsync(setup.CourseId, default);
        return report!.Students.Single(item => item.StudentNumber == number);
    }
}
