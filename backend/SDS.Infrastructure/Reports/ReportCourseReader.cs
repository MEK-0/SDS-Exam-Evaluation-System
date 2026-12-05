// Rapor başlığında kullanılan ders, bölüm, fakülte, dönem ve öğretim elemanı bilgisini okur.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Reports;

internal static class ReportCourseReader
{
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static async Task<ReportCourseInfo> ReadAsync(SdsDbContext dbContext, Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new
            {
                Faculty = item.Department.Faculty.Name,
                Department = item.Department.Name,
                item.Code,
                item.Name,
                Year = item.AcademicYear.Name,
                item.Term.Season
            })
            .SingleAsync(cancellationToken);
        var instructors = await dbContext.CourseStaff.AsNoTracking()
            .Where(item => item.CourseId == courseId && item.Kind == CourseStaffKind.Responsible)
            .Select(item => item.User.DisplayName)
            .ToListAsync(cancellationToken);
        return new ReportCourseInfo(
            course.Faculty,
            course.Department,
            course.Code,
            course.Name,
            course.Year,
            course.Season == TermSeason.Fall ? "Güz" : "Bahar",
            instructors.OrderBy(item => item, StringComparer.CurrentCulture).ToList());
    }

    public static DateOnly Today()
    {
        return DateOnly.FromDateTime(DateTime.UtcNow.Add(TurkeyOffset));
    }
}
