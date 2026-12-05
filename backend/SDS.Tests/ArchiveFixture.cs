// Dönem karşılaştırması ve soru bankası testleri için aynı katalog dersinin gerçek servislerle puanlanmış dönemliklerini kurar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.LearningOutcomes;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;

namespace SDS.Tests;

internal sealed record Offering(Guid CourseId, Guid TermId, IReadOnlyList<Guid> ExamIds);

internal static class ArchiveFixture
{
    public const string AbsentNumber = "900000009";

    public static async Task<Offering> AddOfferingAsync(ScoringFixture fixture, string year, IReadOnlyList<string> studentAnswers, LearningOutcomeSetVersion version, params ExamType[] types)
    {
        var context = fixture.Context;
        var source = await context.Courses.AsNoTracking().SingleAsync(item => item.Id == fixture.CourseId);
        var sourceYear = await context.AcademicYears.SingleAsync(item => item.Id == source.AcademicYearId);
        if (!sourceYear.Name.StartsWith("9999-", StringComparison.Ordinal)) sourceYear.Name = $"9999-{sourceYear.Id}";
        var academicYear = new AcademicYear { Id = Guid.NewGuid(), Name = year };
        var term = new Term { Id = Guid.NewGuid(), AcademicYearId = academicYear.Id, Season = TermSeason.Fall, Status = TermStatus.Open };
        var course = new Course { Id = Guid.NewGuid(), Code = source.Code, Name = source.Name, AcademicYearId = academicYear.Id, DepartmentId = source.DepartmentId, TermId = term.Id, CatalogCourseId = source.CatalogCourseId, OutcomeSetVersionId = version.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        context.AddRange(academicYear, term, course);
        context.CourseStaff.Add(new CourseStaff { CourseId = course.Id, UserId = fixture.UserId, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();
        var examIds = new List<Guid>();
        foreach (var type in types) examIds.Add(await AddExamAsync(fixture, course.Id, type, studentAnswers, version));
        return new Offering(course.Id, term.Id, examIds);
    }

    public static async Task<LearningOutcomeSetVersion> AddVersionAsync(ScoringFixture fixture, int versionNo, params string[] descriptions)
    {
        var catalogCourseId = await CatalogCourseIdAsync(fixture);
        var version = TestCatalog.AddVersion(fixture.Context, catalogCourseId, versionNo, LearningOutcomeSource.Manual, descriptions);
        await fixture.Context.SaveChangesAsync();
        return version;
    }

    public static Task<Guid> CatalogCourseIdAsync(ScoringFixture fixture)
    {
        return fixture.Context.Courses.AsNoTracking().Where(item => item.Id == fixture.CourseId).Select(item => item.CatalogCourseId).SingleAsync();
    }

    public static async Task<Guid> AddExamAsync(ScoringFixture fixture, Guid courseId, ExamType type, IReadOnlyList<string> studentAnswers, LearningOutcomeSetVersion version)
    {
        var context = fixture.Context;
        var user = fixture.Instructor;
        var access = new AccessPolicy(context, user);
        var templateVersionId = TestOpticalTemplates.AddVersion(context);
        var exam = new Exam { Id = Guid.NewGuid(), OpticalTemplateVersionId = templateVersionId, CourseId = courseId, ExamType = type, EvaluationType = EvaluationType.MultipleChoice, MatchingConfirmed = true, CreatedAt = DateTime.UtcNow };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        context.AddRange(exam, import);
        await context.SaveChangesAsync();
        await new AnswerKeyService(context, access, new AuditLog(context, user), user).UpdateAsync(exam.Id, ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")), default);
        for (var index = 0; index <= studentAnswers.Count; index++)
        {
            var isAbsent = index == studentAnswers.Count;
            var number = isAbsent ? AbsentNumber : (200000001 + index).ToString();
            var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = number, FirstName = "Gizliad", LastName = "Gizlisoyad", SourceFileName = "sinif.xlsx", RowNumber = index + 2 };
            context.ImportedStudents.Add(student);
            OpticalExamRecord? record = null;
            if (!isAbsent)
            {
                record = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = number, BookletType = "A", Answers = studentAnswers[index], IsValid = true, LineNumber = index + 1 };
                context.OpticalExamRecords.Add(record);
            }

            context.StudentMatches.Add(new StudentMatch { Id = Guid.NewGuid(), ExamId = exam.Id, ImportedStudentId = student.Id, OpticalExamRecordId = record?.Id, MatchType = StudentMatchType.Exact, Status = isAbsent ? StudentMatchStatus.Absent : StudentMatchStatus.Matched, IsAbsent = isAbsent, MatchedAt = DateTime.UtcNow, MatchedByUserId = fixture.UserId });
        }

        await context.SaveChangesAsync();
        await new GradeService(context, user, access, new AuditLog(context, user)).CalculateAsync(exam.Id, default);
        var mappings = new SaveLearningOutcomeMappingsRequest
        {
            Mappings = version.Outcomes
                .OrderBy(item => item.DisplayOrder)
                .Select((outcome, index) => new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome.Id, QuestionNumbers = index == 0 ? [1, 2] : [3, 4] })
                .ToList()
        };
        await new LearningOutcomeService(context, access, new AuditLog(context, user)).CompleteExamAsync(exam.Id, new CompleteExamRequest { LearningOutcomeMappings = mappings }, default);
        return exam.Id;
    }

    public static ICurrentUser UserOf(Guid id) => new FixtureUser(id, UserRole.Instructor);
}
