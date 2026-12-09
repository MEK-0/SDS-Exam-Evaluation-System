// Sınavdan ya da genel olarak boş optik form PDF'i üretir; soru sayısı sınırını ve ders erişimini denetler.
using Microsoft.EntityFrameworkCore;
using SDS.Application.OpticalForms;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class OpticalFormService(SdsDbContext dbContext, IAccessPolicy accessPolicy) : IOpticalFormService
{
    private const string FileName = "bos-optik-form.pdf";

    public async Task<ReportFile?> GenerateForExamAsync(Guid examId, int? questionCount, bool showBooklet, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking()
            .Include(item => item.AnswerKey!).ThenInclude(item => item.Booklets)
            .SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        if (exam.EvaluationType == EvaluationType.OpenEnded) throw new InvalidOperationException("Optik form yalnızca çoktan seçmeli ve karma sınavlarda kullanılabilir.");
        var count = Validate(questionCount ?? (exam.AnswerKey is { QuestionCount: > 0 } key ? key.QuestionCount : OpticalFormLayout.DefaultQuestions));
        var hasManyBooklets = exam.AnswerKey is not null && exam.AnswerKey.Booklets.Count > 1;
        var course = await ReportCourseReader.ReadAsync(dbContext, exam.CourseId, cancellationToken);
        var header = new OpticalFormHeader(
            ReportFormTemplate.University,
            course.FacultyName,
            course.DepartmentName,
            course.CourseCode,
            course.CourseName,
            course.AcademicYear,
            course.TermName,
            exam.ExamDate);
        return Render(new OpticalFormContent(header, count, showBooklet || hasManyBooklets));
    }

    public ReportFile GenerateBlank(int? questionCount, bool showBooklet)
    {
        var count = Validate(questionCount ?? OpticalFormLayout.DefaultQuestions);
        var header = new OpticalFormHeader(ReportFormTemplate.University, null, null, null, null, null, null, null);
        return Render(new OpticalFormContent(header, count, showBooklet));
    }

    private static int Validate(int count)
    {
        if (count < OpticalFormLayout.MinimumQuestions || count > OpticalFormLayout.MaximumQuestions)
        {
            throw new ArgumentException($"Soru sayısı {OpticalFormLayout.MinimumQuestions} ile {OpticalFormLayout.MaximumQuestions} arasında olmalıdır.");
        }

        return count;
    }

    private static ReportFile Render(OpticalFormContent content)
    {
        return new ReportFile(OpticalFormRenderer.Render(content), "application/pdf", FileName);
    }
}
