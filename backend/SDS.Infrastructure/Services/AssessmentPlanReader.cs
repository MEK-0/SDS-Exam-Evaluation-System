// Dersin geçerli değerlendirme planını (kayıtlı sürüm ya da fakülte not kuralı) ve dönem değerlendirmesinin açılıp açılmadığını okur.
using Microsoft.EntityFrameworkCore;
using SDS.Application.AssessmentPlans;
using SDS.Application.GradingPolicies;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record EffectiveAssessmentPlan(
    Guid? VersionId,
    int VersionNo,
    AssessmentWeights Weights,
    PlanMakeUpRule MakeUpRule,
    MakeUpPolicy MakeUpPolicy,
    ComponentCombineRule CombineRule,
    AssessmentGroupPlan? Groups = null);

internal sealed class AssessmentPlanReader(SdsDbContext dbContext, IGradingPolicyReader policies)
{
    public async Task<EffectiveAssessmentPlan> GetAsync(Guid courseId, GradingPolicySnapshot policy, CancellationToken cancellationToken)
    {
        var version = await dbContext.CourseAssessmentPlanVersions.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .OrderByDescending(item => item.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);
        return Resolve(version, policy);
    }

    public async Task<IReadOnlySet<Guid>> GetEvaluableCourseIdsAsync(IReadOnlyCollection<Course> courses, CancellationToken cancellationToken)
    {
        var ids = courses.Select(item => item.Id).ToList();
        var frozen = (await dbContext.TermResults.AsNoTracking().Where(item => ids.Contains(item.CourseId)).Select(item => item.CourseId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        frozen.UnionWith(await dbContext.CourseTermFreezes.AsNoTracking().Where(item => ids.Contains(item.CourseId)).Select(item => item.CourseId).ToListAsync(cancellationToken));
        var versions = (await dbContext.CourseAssessmentPlanVersions.AsNoTracking().Where(item => ids.Contains(item.CourseId)).ToListAsync(cancellationToken)).ToLookup(item => item.CourseId);
        var withProjectGrades = (await dbContext.ProjectGradeImports.AsNoTracking().Where(item => ids.Contains(item.Exam.CourseId)).Select(item => item.Exam.CourseId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var snapshots = new Dictionary<(Guid FacultyId, Guid TermId), GradingPolicySnapshot>();
        var evaluable = new HashSet<Guid>();
        foreach (var course in courses)
        {
            var completedTypes = course.Exams.Where(item => item.Status == ExamStatus.Completed).Select(item => item.ExamType).Distinct().ToList();
            if (course.Term.Status != TermStatus.Open && frozen.Contains(course.Id))
            {
                evaluable.Add(course.Id);
                continue;
            }
            var hasProjectGrades = withProjectGrades.Contains(course.Id);
            if (completedTypes.Count == 0 && !hasProjectGrades) continue;
            var key = (course.Department.FacultyId, course.TermId);
            if (!snapshots.TryGetValue(key, out var policy))
            {
                policy = await policies.GetForTermAsync(key.FacultyId, key.TermId, cancellationToken);
                snapshots[key] = policy;
            }
            var plan = Resolve(versions[course.Id].OrderByDescending(item => item.VersionNo).FirstOrDefault(), policy);
            if (plan.Weights.MissingComponents(completedTypes, hasProjectGrades).Count == 0) evaluable.Add(course.Id);
        }
        return evaluable;
    }

    public static AssessmentWeights WeightsOf(CourseAssessmentPlanVersion version)
    {
        return new AssessmentWeights(version.MidtermWeight, version.FinalWeight, version.ProjectWeight, version.HomeworkWeight, version.PracticeWeight, version.QuizWeight);
    }

    private static EffectiveAssessmentPlan Resolve(CourseAssessmentPlanVersion? version, GradingPolicySnapshot policy)
    {
        if (version is null)
        {
            return new EffectiveAssessmentPlan(null, 0, new AssessmentWeights(policy.MidtermWeight, policy.FinalWeight), PlanMakeUpRule.FacultyRule, policy.MakeUpPolicy, ComponentCombineRule.Average);
        }
        var makeUpPolicy = version.MakeUpRule switch
        {
            PlanMakeUpRule.ReplacesFinal => MakeUpPolicy.ReplacesFinal,
            PlanMakeUpRule.OnlyIfHigher => MakeUpPolicy.OnlyIfHigher,
            _ => policy.MakeUpPolicy
        };
        return new EffectiveAssessmentPlan(version.Id, version.VersionNo, WeightsOf(version), version.MakeUpRule, makeUpPolicy, version.CombineRule, AssessmentGroupPlan.FromVersion(version));
    }
}
