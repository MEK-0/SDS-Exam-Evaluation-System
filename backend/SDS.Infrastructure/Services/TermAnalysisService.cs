// Dönem raporunu erişim kontrolüyle sunar ve rapor dosyasını üretir.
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
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var reading = await new TermReportReader(dbContext, policies).ReadAsync(courseId, cancellationToken);
        if (reading is null) return null;
        if (reading.UnavailableReason is not null) throw new InvalidOperationException(reading.UnavailableReason);
        return reading.Response;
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
        var commentary = await ReadCommentaryAsync(courseId, cancellationToken);
        var model = TermDocumentBuilder.Build(new TermDocumentInput(course, ReportCourseReader.Today(), response, commentary));
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, course.CourseCode, "donem-degerlendirme"));
    }

    private async Task<CommentaryReport?> ReadCommentaryAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var saved = await dbContext.TermCommentaries.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        return saved is null ? null : new CommentaryReport(saved.Text, saved.Source != CommentarySource.Manual, saved.ModelName);
    }
}
