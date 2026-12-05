// Dersin bileşen sonuçlarını değerlendirme planına göre dönem raporuna dönüştürür; kapanmış dönemde sabitlenmiş sonuçları okur.
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class TermAnalysisService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : ITermAnalysisService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<TermAnalysisResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var course = await dbContext.Courses.AsNoTracking().Include(item => item.Term).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        var builder = new TermReportBuilder(dbContext, policies);
        if (course.Term.Status != TermStatus.Open)
        {
            var frozen = await ReadFrozenAsync(courseId, cancellationToken);
            if (frozen is not null) return frozen with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) };
        }
        var computation = await builder.ComputeAsync(courseId, true, cancellationToken);
        if (computation is null) return null;
        var response = TermReportBuilder.BuildResponse(computation.Students, computation.Plan.Weights, computation.Policy.Thresholds.Dc);
        return response with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) };
    }

    public async Task<byte[]?> ExportAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var file = await ExportAsync(courseId, ReportFormat.Xlsx, cancellationToken);
        return file?.Content;
    }

    public async Task<ReportFile?> ExportAsync(Guid courseId, ReportFormat format, CancellationToken cancellationToken)
    {
        var response = await GetAsync(courseId, cancellationToken);
        if (response is null) return null;
        var course = await ReportCourseReader.ReadAsync(dbContext, courseId, cancellationToken);
        var model = TermDocumentBuilder.Build(new TermDocumentInput(course, ReportCourseReader.Today(), response));
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, course.CourseCode, "donem-degerlendirme"));
    }

    private async Task<TermAnalysisResponse?> ReadFrozenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TermResults.AsNoTracking().Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        if (rows.Count == 0) return null;
        var students = rows
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .Select(item => new TermStudentResponse(item.StudentNumber, item.StudentName, item.MidtermScore, item.FinalScore, item.MakeUpScore, item.EffectiveExamScore, item.WeightedScore, item.LetterGrade, item.WeightedScore.HasValue ? "Değerlendirildi" : "Eksik veri", item.ProjectScore, item.HomeworkScore, item.PracticeScore, item.QuizScore, item.NeverAttended))
            .ToList();
        var first = rows[0];
        var weights = new AssessmentWeights(first.MidtermWeight, first.FinalWeight, first.ProjectWeight, first.HomeworkWeight, first.PracticeWeight, first.QuizWeight);
        return TermReportBuilder.BuildResponse(students, weights, first.PassThreshold) with { IsFrozen = true };
    }
}
