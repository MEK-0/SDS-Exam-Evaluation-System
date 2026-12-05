// Dönemin fakültesi için geçerli not kuralı sürümünü okuyan tek okuma noktasıdır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class GradingPolicyReader(SdsDbContext dbContext) : IGradingPolicyReader
{
    public async Task<GradingPolicySnapshot> GetForTermAsync(Guid facultyId, Guid termId, CancellationToken cancellationToken)
    {
        var term = await dbContext.Terms.AsNoTracking().Include(item => item.AcademicYear).SingleOrDefaultAsync(item => item.Id == termId, cancellationToken);
        if (term is null) return GradingPolicySnapshot.Default(facultyId);
        var termKey = TermOrdering.Key(term);
        var versions = await LoadAsync(facultyId, cancellationToken);
        var applicable = versions
            .Where(item => TermOrdering.Compare(item.TermKey, termKey) <= 0)
            .OrderByDescending(item => item.TermKey.Year, StringComparer.Ordinal)
            .ThenByDescending(item => item.TermKey.Season)
            .ThenByDescending(item => item.Snapshot.VersionNo)
            .FirstOrDefault();
        return applicable?.Snapshot ?? GradingPolicySnapshot.Default(facultyId);
    }

    public async Task<GradingPolicySnapshot> GetForCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new { item.TermId, item.Department.FacultyId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("Ders bulunamadı.");
        return await GetForTermAsync(course.FacultyId, course.TermId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<GradingPolicySnapshot>> GetVersionsAsync(Guid facultyId, CancellationToken cancellationToken)
    {
        var versions = await LoadAsync(facultyId, cancellationToken);
        return versions.Select(item => item.Snapshot).OrderByDescending(item => item.VersionNo).ToList();
    }

    public async Task<GradingPolicySnapshot?> GetByIdAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var version = await dbContext.GradingPolicyVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == versionId, cancellationToken);
        return version is null ? null : ToSnapshot(version);
    }

    private async Task<List<VersionRow>> LoadAsync(Guid facultyId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.GradingPolicyVersions.AsNoTracking()
            .Where(item => item.FacultyId == facultyId)
            .Select(item => new { Version = item, Year = item.EffectiveTerm.AcademicYear.Name, item.EffectiveTerm.Season })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new VersionRow((row.Year, (int)row.Season), ToSnapshot(row.Version))).ToList();
    }

    private static GradingPolicySnapshot ToSnapshot(GradingPolicyVersion item)
    {
        var thresholds = new GradeThresholds(item.AaMinimum, item.BaMinimum, item.BbMinimum, item.CbMinimum, item.CcMinimum, item.DcMinimum);
        return new GradingPolicySnapshot(item.Id, item.FacultyId, item.VersionNo, item.EffectiveTermId, thresholds, item.MidtermWeight, item.FinalWeight, item.MakeUpWeight, item.MakeUpPolicy, item.Reason, item.CreatedAt, item.CreatedByUserId, item.OutcomeSuccessThreshold);
    }

    private sealed record VersionRow((string Year, int Season) TermKey, GradingPolicySnapshot Snapshot);
}
