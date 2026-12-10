// Dersin sürümlü değerlendirme planını okur ve gerekçeli, denetlenen yeni sürüm olarak kaydeder.
using Microsoft.EntityFrameworkCore;
using SDS.Application.AssessmentPlans;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

public sealed partial class CourseService
{
    private const string AssessmentPlanTarget = "CourseAssessmentPlanVersion";

    public async Task<AssessmentPlanResponse?> GetAssessmentPlanAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        return await BuildAssessmentPlanAsync(courseId, cancellationToken);
    }

    public async Task<AssessmentPlanResponse?> SaveAssessmentPlanAsync(Guid courseId, SaveAssessmentPlanRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) return null;
        var groups = request.Groups is null ? null : AssessmentGroupPlan.Create(request.Groups);
        var reason = ValidatePlan(request, groups is not null);
        var termStatus = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Term.Status).SingleAsync(cancellationToken);
        if (termStatus != TermStatus.Open) throw new InvalidOperationException("Kapalı ya da arşivlenmiş dönemdeki dersin değerlendirme planı değiştirilemez.");
        await TermWriteGuard.EnsureReportEditableAsync(dbContext, courseId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var previous = await dbContext.CourseAssessmentPlanVersions.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .OrderByDescending(item => item.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);
        var version = new CourseAssessmentPlanVersion
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            VersionNo = (previous?.VersionNo ?? 0) + 1,
            MidtermWeight = request.MidtermWeight,
            FinalWeight = request.FinalWeight,
            ProjectWeight = request.ProjectWeight,
            HomeworkWeight = request.HomeworkWeight,
            PracticeWeight = request.PracticeWeight,
            QuizWeight = request.QuizWeight,
            MakeUpRule = request.MakeUpRule,
            CombineRule = request.CombineRule,
            Reason = reason,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = currentUser.Get().Id
        };
        groups?.Apply(version);
        if (previous is null || !HasSameContent(previous, version))
        {
            dbContext.CourseAssessmentPlanVersions.Add(version);
            var oldValue = previous is null ? null : DescribePlan(previous);
            await auditLog.WriteAsync(AuditActions.AssessmentPlanChanged, AssessmentPlanTarget, version.Id, oldValue, DescribePlan(version), reason, cancellationToken, new AuditContext(CourseId: courseId));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return await BuildAssessmentPlanAsync(courseId, cancellationToken);
    }

    private static string ValidatePlan(SaveAssessmentPlanRequest request, bool grouped)
    {
        if (!Enum.IsDefined(request.MakeUpRule)) throw new ArgumentException("Geçersiz bütünleme seçeneği.");
        if (!Enum.IsDefined(request.CombineRule)) throw new ArgumentException("Geçersiz birleştirme seçeneği.");
        if (!grouped)
        {
            var weights = new[] { request.MidtermWeight, request.FinalWeight, request.ProjectWeight, request.HomeworkWeight, request.PracticeWeight, request.QuizWeight };
            if (weights.Any(item => item is < 0 or > 100)) throw new ArgumentException("Bileşen ağırlıkları 0 ile 100 arasında olmalıdır.");
            if (weights.Any(item => decimal.Round(item, 2) != item)) throw new ArgumentException("Bileşen ağırlıkları en fazla iki ondalık basamaklı olabilir.");
            if (weights.Sum() != 100) throw new ArgumentException("Bileşen ağırlıklarının toplamı tam 100 olmalıdır.");
        }
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0) throw new ArgumentException("Değerlendirme planı değişikliği için gerekçe girilmelidir.");
        if (reason.Length > 1000) throw new ArgumentException("Gerekçe en fazla 1000 karakter olabilir.");
        return reason;
    }

    private static bool HasSameContent(CourseAssessmentPlanVersion left, CourseAssessmentPlanVersion right)
    {
        return AssessmentPlanReader.WeightsOf(left) == AssessmentPlanReader.WeightsOf(right)
            && left.MakeUpRule == right.MakeUpRule
            && left.CombineRule == right.CombineRule
            && GroupSignature(left) == GroupSignature(right);
    }

    private static string GroupSignature(CourseAssessmentPlanVersion version)
    {
        return AssessmentGroupPlan.FromVersion(version)?.Describe() ?? string.Empty;
    }

    private static string DescribePlan(CourseAssessmentPlanVersion version)
    {
        var weights = AssessmentPlanReader.WeightsOf(version);
        var parts = AssessmentWeights.Components.Select(item => FormattableString.Invariant($"{item}={weights.For(item):0.##}"));
        var description = $"Version={version.VersionNo};{string.Join(";", parts)};MakeUpRule={version.MakeUpRule};CombineRule={version.CombineRule}";
        var groups = AssessmentGroupPlan.FromVersion(version);
        return groups is null ? description : $"{description};{groups.Describe()}";
    }

    private async Task<AssessmentPlanResponse> BuildAssessmentPlanAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var termStatus = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Term.Status).SingleAsync(cancellationToken);
        var policies = new GradingPolicyReader(dbContext);
        var policy = await policies.GetForCourseAsync(courseId, cancellationToken);
        var plan = await new AssessmentPlanReader(dbContext, policies).GetAsync(courseId, policy, cancellationToken);
        var versions = await dbContext.CourseAssessmentPlanVersions.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .OrderByDescending(item => item.VersionNo)
            .ToListAsync(cancellationToken);
        var userIds = versions.Where(item => item.CreatedByUserId.HasValue).Select(item => item.CreatedByUserId!.Value).Distinct().ToList();
        var names = await dbContext.Users.AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.DisplayName, cancellationToken);
        var isLocked = termStatus != TermStatus.Open;
        var canEdit = !isLocked && await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken);
        var history = versions
            .Select(item => new AssessmentPlanVersionResponse(item.Id, item.VersionNo, item.MidtermWeight, item.FinalWeight, item.ProjectWeight, item.HomeworkWeight, item.PracticeWeight, item.QuizWeight, item.MakeUpRule, item.CombineRule, item.Reason, item.CreatedAt, item.CreatedByUserId.HasValue && names.TryGetValue(item.CreatedByUserId.Value, out var name) ? name : string.Empty, GroupsOf(item)))
            .ToList();
        return new AssessmentPlanResponse(
            courseId,
            plan.VersionId is null,
            plan.VersionId,
            plan.VersionNo,
            plan.Weights.Midterm,
            plan.Weights.Final,
            plan.Weights.Project,
            plan.Weights.Homework,
            plan.Weights.Practice,
            plan.Weights.Quiz,
            plan.MakeUpRule,
            plan.MakeUpPolicy,
            plan.CombineRule,
            canEdit,
            isLocked,
            termStatus,
            history,
            plan.Groups is null ? null : AssessmentGroupsResponse.From(plan.Groups),
            plan.VersionId is not null && plan.Groups is null);
    }

    private static AssessmentGroupsResponse? GroupsOf(CourseAssessmentPlanVersion version)
    {
        var groups = AssessmentGroupPlan.FromVersion(version);
        return groups is null ? null : AssessmentGroupsResponse.From(groups);
    }
}
