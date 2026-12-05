// Dönem Kapalı/Arşiv olduğunda derslerin dönem sonuçlarını sabitler ve kapalı dönemde sabitlenmiş kurallarla yeniler.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TermResultFreezer(SdsDbContext dbContext, IGradingPolicyReader? policyReader = null)
{
    private const string RefreshReason = "Kapalı dönemde yapılan not değişikliği sonrası dönem sonucu sabitlenmiş kurallarla yenilendi.";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<IReadOnlyList<IncompleteCourseResponse>> FindIncompleteAsync(Guid termId, CancellationToken cancellationToken)
    {
        var builder = new TermReportBuilder(dbContext, policies);
        var incomplete = new List<IncompleteCourseResponse>();
        foreach (var course in await LoadUnfrozenCoursesAsync(termId, cancellationToken))
        {
            var inspection = await builder.InspectAsync(course.Id, cancellationToken);
            if (inspection is null || inspection.IncompleteComponents.Count == 0) continue;
            var components = inspection.IncompleteComponents;
            incomplete.Add(new IncompleteCourseResponse(course.Id, course.Code, course.Name, course.DepartmentName, components, components.Select(ExamTypeCodes.GetDisplayName).ToList(), inspection.Students.Count));
        }
        return incomplete;
    }

    public async Task<int> FreezeAsync(Guid termId, CancellationToken cancellationToken)
    {
        var builder = new TermReportBuilder(dbContext, policies);
        var courses = await LoadUnfrozenCoursesAsync(termId, cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var course in courses)
        {
            var inspection = await builder.InspectAsync(course.Id, cancellationToken)
                ?? throw new InvalidOperationException("Dönem sonuçları sabitlenirken ders bulunamadı.");
            var plan = inspection.Plan;
            var rules = new FrozenRules(plan.Weights, plan.VersionId, plan.CombineRule, plan.MakeUpPolicy, inspection.Policy.VersionId, inspection.Policy.Thresholds.Dc, CalculationMethod.Current);
            var freeze = CreateFreeze(course.Id, termId, rules, now);
            freeze.IncompleteComponents = inspection.IncompleteComponents.Count == 0 ? null : string.Join(',', inspection.IncompleteComponents);
            dbContext.CourseTermFreezes.Add(freeze);
            foreach (var student in inspection.Students)
            {
                var row = new TermResult { Id = Guid.NewGuid(), CourseId = course.Id, TermId = termId, StudentNumber = student.StudentNumber };
                Apply(row, student, rules, now);
                dbContext.TermResults.Add(row);
            }
        }
        return courses.Count;
    }

    public async Task RefreshCourseAsync(Guid courseId, IAuditLog auditLog, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new { item.TermId, item.Term.Status })
            .SingleAsync(cancellationToken);
        if (course.Status != TermStatus.Closed) return;
        var rows = await dbContext.TermResults.Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        var freeze = await dbContext.CourseTermFreezes.SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        if (freeze is null && rows.Count == 0) return;
        var rules = freeze is null ? await DeriveRulesAsync(rows[0], cancellationToken) : RulesOf(freeze);
        CalculationMethod.EnsureSupported(rules.MethodVersion);
        foreach (var row in rows) CalculationMethod.EnsureSupported(row.MethodVersion);
        var thresholds = await LoadThresholdsAsync(rules.PolicyVersionId, cancellationToken);
        var plan = new EffectiveAssessmentPlan(rules.PlanVersionId, 0, rules.Weights, PlanMakeUpRule.FacultyRule, rules.MakeUpPolicy, rules.CombineRule);
        var students = await new TermReportBuilder(dbContext, policies).ComputeWithAsync(courseId, plan, thresholds, cancellationToken);
        var now = DateTime.UtcNow;
        if (freeze is null) dbContext.CourseTermFreezes.Add(CreateFreeze(courseId, course.TermId, rules, rows[0].FinalizedAt));
        var existing = rows.ToDictionary(item => item.StudentNumber, StringComparer.Ordinal);
        var changed = 0;
        foreach (var student in students)
        {
            if (!existing.Remove(student.StudentNumber, out var row))
            {
                row = new TermResult { Id = Guid.NewGuid(), CourseId = courseId, TermId = course.TermId, StudentNumber = student.StudentNumber };
                dbContext.TermResults.Add(row);
                changed++;
            }
            else if (row.WeightedScore != student.WeightedScore || row.LetterGrade != student.LetterGrade) changed++;
            Apply(row, student, rules, now);
        }
        dbContext.TermResults.RemoveRange(existing.Values);
        await auditLog.WriteAsync(AuditActions.TermResultsRecalculated, "Course", courseId, null, $"ChangedStudents={changed + existing.Count}", RefreshReason, cancellationToken, new AuditContext(CourseId: courseId));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReleaseAsync(Guid termId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TermResults.Where(item => item.TermId == termId).ToListAsync(cancellationToken);
        var freezes = await dbContext.CourseTermFreezes.Where(item => item.TermId == termId).ToListAsync(cancellationToken);
        dbContext.TermResults.RemoveRange(rows);
        dbContext.CourseTermFreezes.RemoveRange(freezes);
    }

    private async Task<List<UnfrozenCourse>> LoadUnfrozenCoursesAsync(Guid termId, CancellationToken cancellationToken)
    {
        return await dbContext.Courses.AsNoTracking()
            .Where(item => item.TermId == termId)
            .Where(item => !dbContext.CourseTermFreezes.Any(freeze => freeze.CourseId == item.Id))
            .Where(item => !dbContext.TermResults.Any(row => row.CourseId == item.Id))
            .OrderBy(item => item.Code)
            .Select(item => new UnfrozenCourse(item.Id, item.Code, item.Name, item.Department.Name))
            .ToListAsync(cancellationToken);
    }

    private async Task<FrozenRules> DeriveRulesAsync(TermResult row, CancellationToken cancellationToken)
    {
        var weights = new AssessmentWeights(row.MidtermWeight, row.FinalWeight, row.ProjectWeight, row.HomeworkWeight, row.PracticeWeight, row.QuizWeight);
        var policy = row.GradingPolicyVersionId.HasValue ? await policies.GetByIdAsync(row.GradingPolicyVersionId.Value, cancellationToken) : null;
        var version = row.AssessmentPlanVersionId.HasValue
            ? await dbContext.CourseAssessmentPlanVersions.AsNoTracking().SingleAsync(item => item.Id == row.AssessmentPlanVersionId.Value, cancellationToken)
            : null;
        var facultyMakeUp = policy?.MakeUpPolicy ?? GradingPolicySnapshot.Default(Guid.Empty).MakeUpPolicy;
        var makeUp = version?.MakeUpRule switch
        {
            PlanMakeUpRule.ReplacesFinal => MakeUpPolicy.ReplacesFinal,
            PlanMakeUpRule.OnlyIfHigher => MakeUpPolicy.OnlyIfHigher,
            _ => facultyMakeUp
        };
        return new FrozenRules(weights, row.AssessmentPlanVersionId, version?.CombineRule ?? ComponentCombineRule.Average, makeUp, row.GradingPolicyVersionId, row.PassThreshold, row.MethodVersion);
    }

    private async Task<GradeThresholds> LoadThresholdsAsync(Guid? policyVersionId, CancellationToken cancellationToken)
    {
        if (!policyVersionId.HasValue) return GradeThresholds.SeedDefault;
        var snapshot = await policies.GetByIdAsync(policyVersionId.Value, cancellationToken)
            ?? throw new InvalidOperationException("Sabitlenen not kuralı sürümü bulunamadı.");
        return snapshot.Thresholds;
    }

    private static FrozenRules RulesOf(CourseTermFreeze freeze)
    {
        var weights = new AssessmentWeights(freeze.MidtermWeight, freeze.FinalWeight, freeze.ProjectWeight, freeze.HomeworkWeight, freeze.PracticeWeight, freeze.QuizWeight);
        return new FrozenRules(weights, freeze.AssessmentPlanVersionId, freeze.CombineRule, freeze.MakeUpPolicy, freeze.GradingPolicyVersionId, freeze.PassThreshold, freeze.MethodVersion);
    }

    private static CourseTermFreeze CreateFreeze(Guid courseId, Guid termId, FrozenRules rules, DateTime frozenAt)
    {
        return new CourseTermFreeze
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            TermId = termId,
            MidtermWeight = rules.Weights.Midterm,
            FinalWeight = rules.Weights.Final,
            ProjectWeight = rules.Weights.Project,
            HomeworkWeight = rules.Weights.Homework,
            PracticeWeight = rules.Weights.Practice,
            QuizWeight = rules.Weights.Quiz,
            AssessmentPlanVersionId = rules.PlanVersionId,
            CombineRule = rules.CombineRule,
            MakeUpPolicy = rules.MakeUpPolicy,
            GradingPolicyVersionId = rules.PolicyVersionId,
            PassThreshold = rules.PassThreshold,
            MethodVersion = rules.MethodVersion,
            FrozenAt = frozenAt
        };
    }

    private static void Apply(TermResult row, TermStudentResponse student, FrozenRules rules, DateTime finalizedAt)
    {
        row.StudentName = student.StudentName;
        row.MidtermScore = student.MidtermScore;
        row.FinalScore = student.FinalScore;
        row.MakeUpScore = student.MakeUpScore;
        row.EffectiveExamScore = student.EffectiveExamScore;
        row.WeightedScore = student.WeightedScore;
        row.LetterGrade = student.LetterGrade;
        row.ProjectScore = student.ProjectScore;
        row.HomeworkScore = student.HomeworkScore;
        row.PracticeScore = student.PracticeScore;
        row.QuizScore = student.QuizScore;
        row.MidtermWeight = rules.Weights.Midterm;
        row.FinalWeight = rules.Weights.Final;
        row.ProjectWeight = rules.Weights.Project;
        row.HomeworkWeight = rules.Weights.Homework;
        row.PracticeWeight = rules.Weights.Practice;
        row.QuizWeight = rules.Weights.Quiz;
        row.AssessmentPlanVersionId = rules.PlanVersionId;
        row.NeverAttended = student.NeverAttended;
        row.GradingPolicyVersionId = rules.PolicyVersionId;
        row.PassThreshold = rules.PassThreshold;
        row.MethodVersion = rules.MethodVersion;
        row.FinalizedAt = finalizedAt;
    }

    private sealed record UnfrozenCourse(Guid Id, string Code, string Name, string DepartmentName);

    private sealed record FrozenRules(AssessmentWeights Weights, Guid? PlanVersionId, ComponentCombineRule CombineRule, MakeUpPolicy MakeUpPolicy, Guid? PolicyVersionId, decimal? PassThreshold, int MethodVersion);
}
