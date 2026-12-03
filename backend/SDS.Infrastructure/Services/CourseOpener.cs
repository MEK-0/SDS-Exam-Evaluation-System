// Katalog dersinden dönemlik ders oluşturur ve bir bölümün dönem derslerini toplu açar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class CourseOpener
{
    public static async Task<Course> AddAsync(
        SdsDbContext dbContext,
        IAuditLog auditLog,
        CatalogCourse catalogCourse,
        Term term,
        Guid facultyId,
        Guid? responsibleUserId,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var version = await CatalogLinker.GetCurrentVersionAsync(dbContext, catalogCourse.Id, cancellationToken);
        var now = DateTime.UtcNow;
        var course = new Course
        {
            Id = Guid.NewGuid(),
            Code = catalogCourse.Code,
            Name = catalogCourse.Name,
            AcademicYearId = term.AcademicYearId,
            DepartmentId = catalogCourse.DepartmentId,
            TermId = term.Id,
            CatalogCourseId = catalogCourse.Id,
            OutcomeSetVersionId = version?.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.Courses.Add(course);
        var context = new AuditContext(CourseId: course.Id, FacultyId: facultyId);
        await auditLog.WriteAsync(AuditActions.CourseCreated, "Course", course.Id, null, $"Code={course.Code}", null, cancellationToken, context);
        if (responsibleUserId is null) return course;
        dbContext.CourseStaff.Add(new CourseStaff
        {
            CourseId = course.Id,
            UserId = responsibleUserId.Value,
            Kind = CourseStaffKind.Responsible,
            AssignedByUserId = actorUserId,
            CreatedAt = now
        });
        await auditLog.WriteAsync(AuditActions.ResponsibleAssigned, "Course", course.Id, null, $"UserId={responsibleUserId}", null, cancellationToken, context);
        return course;
    }

    public static async Task<Guid?> FindCoordinatorAsync(SdsDbContext dbContext, CatalogCourse catalogCourse, CancellationToken cancellationToken)
    {
        var userId = catalogCourse.CoordinatorUserId;
        var username = catalogCourse.CoordinatorUsername;
        if (userId is null && username is null) return null;
        return await dbContext.Users
            .Where(item => item.IsActive && (userId != null ? item.Id == userId : item.Username == username))
            .Select(item => (Guid?)item.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public static async Task<OpenTermCoursesResponse> OpenTermAsync(
        SdsDbContext dbContext,
        IAuditLog auditLog,
        Guid departmentId,
        Guid facultyId,
        Term term,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var candidates = await dbContext.CatalogCourses
            .Where(item => item.DepartmentId == departmentId && item.IsActive && item.Season == term.Season)
            .ToListAsync(cancellationToken);
        var opened = await dbContext.Courses
            .Where(item => item.TermId == term.Id && item.DepartmentId == departmentId)
            .Select(item => new { item.Code, item.CatalogCourseId })
            .ToListAsync(cancellationToken);
        var openedCodes = opened.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
        var openedCatalogIds = opened.Select(item => item.CatalogCourseId).ToHashSet();
        var withoutResponsible = new List<CourseWithoutResponsible>();
        var count = 0;
        foreach (var candidate in candidates.OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            if (openedCodes.Contains(candidate.Code) || openedCatalogIds.Contains(candidate.Id)) continue;
            var responsibleId = await FindCoordinatorAsync(dbContext, candidate, cancellationToken);
            var course = await AddAsync(dbContext, auditLog, candidate, term, facultyId, responsibleId, actorUserId, cancellationToken);
            count++;
            if (responsibleId is null) withoutResponsible.Add(new CourseWithoutResponsible(course.Id, course.Code, course.Name, candidate.CoordinatorName));
        }
        return new OpenTermCoursesResponse(candidates.Count, count, candidates.Count - count, withoutResponsible);
    }
}
