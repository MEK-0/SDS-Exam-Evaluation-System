// Denetim kaydını veritabanı bağlamına ekler; kayıt çağıranın SaveChanges çağrısıyla aynı işlemde yazılır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class AuditLog(SdsDbContext dbContext, ICurrentUser currentUser) : IAuditLog
{
    public async Task WriteAsync(
        string action,
        string targetType,
        Guid? targetId,
        string? oldValue,
        string? newValue,
        string? reason,
        CancellationToken cancellationToken,
        AuditContext? context = null)
    {
        var courseId = context?.CourseId;
        var facultyId = context?.FacultyId;
        if (courseId is null && facultyId is null) (courseId, facultyId) = await ResolveScopeAsync(targetType, targetId, cancellationToken);
        else if (facultyId is null && courseId is not null) facultyId = await GetCourseFacultyAsync(courseId.Value, cancellationToken);
        dbContext.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            ActorUserId = context?.ActorUserId ?? currentUser.Get().Id,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            FacultyId = facultyId,
            CourseId = courseId,
            ReversesEntryId = context?.ReversesEntryId,
            OldValue = oldValue,
            NewValue = newValue,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task<(Guid? CourseId, Guid? FacultyId)> ResolveScopeAsync(string targetType, Guid? targetId, CancellationToken cancellationToken)
    {
        if (targetId is null) return (null, null);
        var id = targetId.Value;
        switch (targetType)
        {
            case "Course":
                return (id, await GetCourseFacultyAsync(id, cancellationToken));
            case "Exam":
                var examCourseId = await dbContext.Exams.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.CourseId).SingleOrDefaultAsync(cancellationToken);
                return examCourseId is null ? (null, null) : (examCourseId, await GetCourseFacultyAsync(examCourseId.Value, cancellationToken));
            case "Faculty":
                return (null, id);
            case "Department":
                return (null, await dbContext.Departments.AsNoTracking().Where(item => item.Id == id).Select(item => (Guid?)item.FacultyId).SingleOrDefaultAsync(cancellationToken));
            case "User":
                var departmentFaculty = await dbContext.Users.AsNoTracking().Where(item => item.Id == id && item.DepartmentId != null).Select(item => (Guid?)item.Department!.FacultyId).SingleOrDefaultAsync(cancellationToken);
                return (null, departmentFaculty);
            default:
                return (null, null);
        }
    }

    private async Task<Guid?> GetCourseFacultyAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => (Guid?)item.Department.FacultyId).SingleOrDefaultAsync(cancellationToken);
    }
}
