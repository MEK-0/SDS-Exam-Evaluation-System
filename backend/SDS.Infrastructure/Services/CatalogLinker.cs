// Katalog dersini bulur veya oluşturur ve öğrenme çıktısı seti sürümlerini yönetir.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record OutcomeDraft(string Code, string Description, int DisplayOrder);

internal static class CatalogLinker
{
    public static async Task<CatalogCourse> EnsureCatalogCourseAsync(SdsDbContext dbContext, Guid departmentId, string code, string name, CancellationToken cancellationToken)
    {
        var existing = await dbContext.CatalogCourses.SingleOrDefaultAsync(item => item.DepartmentId == departmentId && item.Code == code, cancellationToken);
        if (existing is not null) return existing;
        var now = DateTime.UtcNow;
        var created = new CatalogCourse { Id = Guid.NewGuid(), DepartmentId = departmentId, Code = code, Name = name, IsActive = true, CreatedAt = now, UpdatedAt = now };
        dbContext.CatalogCourses.Add(created);
        return created;
    }

    public static async Task<LearningOutcomeSetVersion?> GetCurrentVersionAsync(SdsDbContext dbContext, Guid catalogCourseId, CancellationToken cancellationToken)
    {
        var versions = await dbContext.LearningOutcomeSetVersions.AsNoTracking()
            .Where(item => item.CatalogCourseId == catalogCourseId)
            .ToListAsync(cancellationToken);
        return SelectCurrent(versions);
    }

    public static LearningOutcomeSetVersion? SelectCurrent(IReadOnlyCollection<LearningOutcomeSetVersion> versions)
    {
        var published = versions.Where(item => item.Source is not (LearningOutcomeSource.Manual or LearningOutcomeSource.Migration)).ToList();
        var candidates = published.Count > 0 ? published : versions;
        return candidates.OrderByDescending(item => item.VersionNo).FirstOrDefault();
    }

    public static async Task<LearningOutcomeSetVersion> AddVersionAsync(SdsDbContext dbContext, Guid catalogCourseId, IReadOnlyCollection<OutcomeDraft> outcomes, LearningOutcomeSource source, Guid? userId, CancellationToken cancellationToken)
    {
        var lastNumber = await dbContext.LearningOutcomeSetVersions
            .Where(item => item.CatalogCourseId == catalogCourseId)
            .Select(item => (int?)item.VersionNo)
            .MaxAsync(cancellationToken) ?? 0;
        var now = DateTime.UtcNow;
        var version = new LearningOutcomeSetVersion { Id = Guid.NewGuid(), CatalogCourseId = catalogCourseId, VersionNo = lastNumber + 1, CreatedAt = now, CreatedByUserId = userId, Source = source };
        version.Outcomes = outcomes.Select(item => new LearningOutcome { Id = Guid.NewGuid(), SetVersionId = version.Id, Code = item.Code, Description = item.Description, DisplayOrder = item.DisplayOrder, CreatedAt = now }).ToList();
        dbContext.LearningOutcomeSetVersions.Add(version);
        return version;
    }
}
