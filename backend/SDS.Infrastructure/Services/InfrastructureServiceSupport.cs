// Infrastructure servislerinin ortak entity dönüşümlerini sunar.
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Grades;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal static class InfrastructureServiceSupport
{
    public static CourseResponse ToResponse(Course course) => new(course.Id, course.Code, course.Name, course.AcademicYearId, course.AcademicYear.Name, course.Staff.Count, course.Exams.Count, IsTermEvaluationAvailable(course.Exams.Select(item => (item.ExamType, item.Status))), course.DepartmentId, course.Department.Name, course.TermId, TermDisplayName(course), course.Term.Season, course.CatalogCourseId, course.OutcomeSetVersionId);

    public static string TermDisplayName(Course course) => $"{course.AcademicYear.Name} {(course.Term.Season == TermSeason.Fall ? "Güz" : "Bahar")}";

    public static bool IsTermEvaluationAvailable(IEnumerable<(ExamType Type, ExamStatus Status)> exams)
    {
        var completed = exams.Where(item => item.Status == ExamStatus.Completed).Select(item => item.Type).ToHashSet();
        return completed.Contains(ExamType.Midterm) && (completed.Contains(ExamType.Final) || completed.Contains(ExamType.MakeUp));
    }

    public static void EnsureNotCompleted(Exam exam, string message)
    {
        if (exam.Status == ExamStatus.Completed) throw new InvalidOperationException(message);
    }

    public static ExamResponse ToResponse(Exam exam) => ToResponse(exam, exam.OpticalTemplateVersion);

    public static ExamResponse ToResponse(Exam exam, OpticalTemplateVersion version)
    {
        return new ExamResponse(
            exam.Id,
            exam.CourseId,
            exam.ExamType,
            exam.EvaluationType,
            exam.Status,
            exam.CreatedAt,
            version.OpticalTemplateId,
            version.OpticalTemplate.Name,
            version.Id,
            version.VersionNo);
    }
}
