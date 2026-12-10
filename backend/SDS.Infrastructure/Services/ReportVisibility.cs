// Dersin personeli olmayan yönetim kullanıcısının rapor verisini yalnız bölüm başkanlığına gönderilmiş derslerde görmesini sağlar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.ReportSubmissions;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class ReportVisibility
{
    public static async Task EnsureVisibleAsync(SdsDbContext dbContext, IAccessPolicy accessPolicy, Guid courseId, CancellationToken cancellationToken)
    {
        if (await accessPolicy.CanEditCourseAsync(courseId, cancellationToken)) return;
        var status = await dbContext.CourseReportSubmissions.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .Select(item => (ReportSubmissionStatus?)item.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (status is ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted) return;
        throw new UnauthorizedAccessException(ReportSubmissionMessages.NotSubmitted);
    }
}
