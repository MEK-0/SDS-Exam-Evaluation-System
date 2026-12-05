// Dönem Kapalı/Arşiv olduğunda derslerin dönem sonuçlarını o anki not kuralı sürümüyle sabitler.
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TermResultFreezer(SdsDbContext dbContext, IGradingPolicyReader? policyReader = null)
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<int> FreezeAsync(Guid termId, CancellationToken cancellationToken)
    {
        var builder = new TermReportBuilder(dbContext, policies);
        var courseIds = await dbContext.Courses.AsNoTracking().Where(item => item.TermId == termId).Select(item => item.Id).ToListAsync(cancellationToken);
        var alreadyFrozen = await dbContext.TermResults.AsNoTracking().Where(item => item.TermId == termId).Select(item => item.CourseId).Distinct().ToListAsync(cancellationToken);
        var frozenCourses = 0;
        var now = DateTime.UtcNow;
        foreach (var courseId in courseIds.Where(item => !alreadyFrozen.Contains(item)))
        {
            var computation = await builder.ComputeAsync(courseId, false, cancellationToken);
            if (computation is null || computation.Students.Count == 0) continue;
            var policy = computation.Policy;
            var weights = computation.Plan.Weights;
            foreach (var student in computation.Students)
            {
                dbContext.TermResults.Add(new TermResult
                {
                    Id = Guid.NewGuid(),
                    CourseId = courseId,
                    TermId = termId,
                    StudentNumber = student.StudentNumber,
                    StudentName = student.StudentName,
                    MidtermScore = student.MidtermScore,
                    FinalScore = student.FinalScore,
                    MakeUpScore = student.MakeUpScore,
                    EffectiveExamScore = student.EffectiveExamScore,
                    WeightedScore = student.WeightedScore,
                    LetterGrade = student.LetterGrade,
                    ProjectScore = student.ProjectScore,
                    HomeworkScore = student.HomeworkScore,
                    PracticeScore = student.PracticeScore,
                    QuizScore = student.QuizScore,
                    MidtermWeight = weights.Midterm,
                    FinalWeight = weights.Final,
                    ProjectWeight = weights.Project,
                    HomeworkWeight = weights.Homework,
                    PracticeWeight = weights.Practice,
                    QuizWeight = weights.Quiz,
                    AssessmentPlanVersionId = computation.Plan.VersionId,
                    NeverAttended = student.NeverAttended,
                    GradingPolicyVersionId = policy.VersionId,
                    PassThreshold = policy.Thresholds.Dc,
                    FinalizedAt = now
                });
            }
            frozenCourses++;
        }
        return frozenCourses;
    }

    public async Task ReleaseAsync(Guid termId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TermResults.Where(item => item.TermId == termId).ToListAsync(cancellationToken);
        dbContext.TermResults.RemoveRange(rows);
    }
}
