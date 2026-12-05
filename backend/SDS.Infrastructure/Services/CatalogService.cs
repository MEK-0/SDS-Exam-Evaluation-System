// Katalog derslerini bölüm kapsamında listeler ve dönemlik dersin öğrenme çıktısı sürümünü değiştirir.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Catalog;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class CatalogService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog auditLog) : ICatalogService
{
    private const string CompletedExamMessage = "Tamamlanmış sınavı olan dersin öğrenme çıktısı sürümü değiştirilemez.";

    public async Task<IReadOnlyCollection<CatalogCourseResponse>?> GetDepartmentCoursesAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanCreateCourseAsync(departmentId, cancellationToken)) return null;
        var courses = await dbContext.CatalogCourses.AsNoTracking()
            .Where(item => item.DepartmentId == departmentId)
            .Include(item => item.OutcomeSetVersions)
            .ThenInclude(item => item.Outcomes)
            .ToListAsync(cancellationToken);
        return courses
            .OrderBy(item => item.Semester ?? int.MaxValue)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .Select(item => ToResponse(item, CatalogLinker.SelectCurrent(item.OutcomeSetVersions.ToList())))
            .ToList();
    }

    public async Task<CatalogCourseDetailResponse?> GetCourseAsync(Guid catalogCourseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.CatalogCourses.AsNoTracking()
            .Include(item => item.OutcomeSetVersions)
            .ThenInclude(item => item.Outcomes)
            .SingleOrDefaultAsync(item => item.Id == catalogCourseId, cancellationToken);
        if (course is null || !await accessPolicy.CanCreateCourseAsync(course.DepartmentId, cancellationToken)) return null;
        var current = CatalogLinker.SelectCurrent(course.OutcomeSetVersions.ToList());
        return new CatalogCourseDetailResponse(ToResponse(course, current), current is null ? null : ToResponse(current), course.OutcomeSetVersions.Count);
    }

    public async Task<CourseOutcomeSetResponse?> GetOutcomeSetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var course = await dbContext.Courses.AsNoTracking().SingleAsync(item => item.Id == courseId, cancellationToken);
        return await BuildOutcomeSetAsync(course, cancellationToken);
    }

    public async Task<ChangeOutcomeSetResponse?> ChangeOutcomeSetAsync(Guid courseId, ChangeOutcomeSetRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOutcomesEditableAsync(dbContext, courseId, cancellationToken);
        if (!request.Confirm) throw new ArgumentException("Öğrenme çıktısı sürümünü değiştirmek için onay vermelisiniz.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var course = await dbContext.Courses.SingleAsync(item => item.Id == courseId, cancellationToken);
        var versionExists = await dbContext.LearningOutcomeSetVersions
            .AnyAsync(item => item.Id == request.VersionId && item.CatalogCourseId == course.CatalogCourseId, cancellationToken);
        if (!versionExists) throw new ArgumentException("Seçilen öğrenme çıktısı sürümü bu derse ait değil.");
        if (course.OutcomeSetVersionId == request.VersionId)
        {
            return new ChangeOutcomeSetResponse(await BuildOutcomeSetAsync(course, cancellationToken), 0, []);
        }
        if (await HasCompletedExamAsync(courseId, cancellationToken)) throw new InvalidOperationException(CompletedExamMessage);
        var links = await dbContext.QuestionLearningOutcomes
            .Include(item => item.Exam)
            .Where(item => item.Exam.CourseId == courseId && item.LearningOutcome.SetVersionId != request.VersionId)
            .ToListAsync(cancellationToken);
        var affected = links
            .GroupBy(item => item.ExamId)
            .Select(group => new AffectedExamResponse(group.Key, group.First().Exam.ExamType, group.Count()))
            .ToList();
        dbContext.QuestionLearningOutcomes.RemoveRange(links);
        var previousVersionId = course.OutcomeSetVersionId;
        course.OutcomeSetVersionId = request.VersionId;
        course.UpdatedAt = DateTime.UtcNow;
        await auditLog.WriteAsync(AuditActions.OutcomeSetVersionChanged, "Course", courseId, previousVersionId?.ToString(), $"{request.VersionId}; RemovedMappings={links.Count}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ChangeOutcomeSetResponse(await BuildOutcomeSetAsync(course, cancellationToken), links.Count, affected);
    }

    private async Task<bool> HasCompletedExamAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return await dbContext.Exams.AnyAsync(item => item.CourseId == courseId && item.Status == ExamStatus.Completed, cancellationToken);
    }

    private async Task<CourseOutcomeSetResponse> BuildOutcomeSetAsync(Course course, CancellationToken cancellationToken)
    {
        var versions = await dbContext.LearningOutcomeSetVersions.AsNoTracking()
            .Where(item => item.CatalogCourseId == course.CatalogCourseId)
            .Include(item => item.Outcomes)
            .ToListAsync(cancellationToken);
        var bound = versions.SingleOrDefault(item => item.Id == course.OutcomeSetVersionId);
        var current = CatalogLinker.SelectCurrent(versions);
        var hasCompleted = await HasCompletedExamAsync(course.Id, cancellationToken);
        var allowed = await accessPolicy.CanManageCourseStaffAsync(course.Id, cancellationToken);
        var differs = current is not null && current.Id != course.OutcomeSetVersionId;
        var isTermOpen = await TermWriteGuard.IsOpenAsync(dbContext, course.Id, cancellationToken);
        var blockedReason = !isTermOpen
            ? TermWriteGuard.OutcomesLockedMessage
            : hasCompleted
                ? CompletedExamMessage
                : allowed ? null : "Sürümü yalnız sorumlu öğretim elemanı veya bölüm yönetimi değiştirebilir.";
        var draftMappings = differs
            ? await dbContext.QuestionLearningOutcomes.CountAsync(item => item.Exam.CourseId == course.Id && item.Exam.Status != ExamStatus.Completed && item.LearningOutcome.SetVersionId != current!.Id, cancellationToken)
            : 0;
        return new CourseOutcomeSetResponse(
            course.Id,
            course.CatalogCourseId,
            bound is null ? null : ToResponse(bound),
            current is null ? null : ToResponse(current),
            differs && allowed && !hasCompleted && isTermOpen,
            blockedReason,
            draftMappings);
    }

    private static CatalogCourseResponse ToResponse(CatalogCourse course, LearningOutcomeSetVersion? current)
    {
        return new CatalogCourseResponse(
            course.Id,
            course.DepartmentId,
            course.Code,
            course.Name,
            course.Semester,
            course.Season,
            course.Ects,
            course.Credit,
            course.Type,
            course.CoordinatorUserId,
            course.CoordinatorUsername,
            course.CoordinatorName,
            course.IsActive,
            current?.Id,
            current?.VersionNo,
            current?.Outcomes.Count ?? 0);
    }

    private static OutcomeSetVersionResponse ToResponse(LearningOutcomeSetVersion version)
    {
        var outcomes = version.Outcomes
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .Select(item => new CatalogOutcomeResponse(item.Id, item.Code, item.Description, item.DisplayOrder))
            .ToList();
        return new OutcomeSetVersionResponse(version.Id, version.VersionNo, version.Source, version.CreatedAt, outcomes);
    }
}
