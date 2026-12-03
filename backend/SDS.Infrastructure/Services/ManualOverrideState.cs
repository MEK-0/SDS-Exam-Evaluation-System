// Geri alınmış not düzeltmelerini ve ters kayıtlarını ayıklayarak hâlâ geçerli elle düzeltmeleri belirler.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class ManualOverrideState
{
    public static async Task<IReadOnlySet<Guid>> GetNeutralizedIdsAsync(
        SdsDbContext dbContext,
        IEnumerable<ExamResult> results,
        CancellationToken cancellationToken)
    {
        var adjustmentIds = results
            .SelectMany(item => item.Adjustments)
            .Select(item => (Guid?)item.Id)
            .ToList();
        var undos = await dbContext.AuditEntries
            .AsNoTracking()
            .Where(item => item.Action == AuditActions.UndoGradeAdjustment && adjustmentIds.Contains(item.TargetId))
            .Select(item => new { Inverse = item.TargetId, item.ReversesEntryId })
            .ToListAsync(cancellationToken);
        var reversedEntryIds = undos.Where(item => item.ReversesEntryId.HasValue).Select(item => item.ReversesEntryId!.Value).ToList();
        var originals = await dbContext.AuditEntries
            .AsNoTracking()
            .Where(item => reversedEntryIds.Contains(item.Id))
            .Select(item => item.TargetId)
            .ToListAsync(cancellationToken);
        return undos
            .Select(item => item.Inverse)
            .Concat(originals)
            .Where(item => item.HasValue)
            .Select(item => item!.Value)
            .ToHashSet();
    }

    public static bool HasActiveOverride(ExamResult result, IReadOnlySet<Guid> neutralizedIds)
    {
        return result.Adjustments.Any(item => item.Type == GradeAdjustmentType.ManualOverride && !neutralizedIds.Contains(item.Id));
    }
}
