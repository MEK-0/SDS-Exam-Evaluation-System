// Fakülte not kuralı sürümlerinin okuma sözleşmesini ve dönem için geçerli kural özetini tanımlar.
using SDS.Application.Grades;
using SDS.Domain.Entities;

namespace SDS.Application.GradingPolicies;

public sealed record GradingPolicySnapshot(
    Guid? VersionId,
    Guid FacultyId,
    int VersionNo,
    Guid? EffectiveTermId,
    GradeThresholds Thresholds,
    decimal MidtermWeight,
    decimal FinalWeight,
    decimal MakeUpWeight,
    MakeUpPolicy MakeUpPolicy,
    string Reason,
    DateTime? CreatedAt,
    Guid? CreatedByUserId,
    decimal OutcomeSuccessThreshold = GradingPolicySnapshot.DefaultOutcomeSuccessThreshold)
{
    public const decimal DefaultOutcomeSuccessThreshold = 60m;

    public static GradingPolicySnapshot Default(Guid facultyId)
    {
        return new GradingPolicySnapshot(null, facultyId, 0, null, GradeThresholds.SeedDefault, 40, 60, 60, MakeUpPolicy.ReplacesFinal, string.Empty, null, null);
    }
}

public interface IGradingPolicyReader
{
    Task<GradingPolicySnapshot> GetForTermAsync(Guid facultyId, Guid termId, CancellationToken cancellationToken);

    Task<GradingPolicySnapshot> GetForCourseAsync(Guid courseId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<GradingPolicySnapshot>> GetVersionsAsync(Guid facultyId, CancellationToken cancellationToken);

    Task<GradingPolicySnapshot?> GetByIdAsync(Guid versionId, CancellationToken cancellationToken);
}
