// Dersin değerlendirme planına ve dönemin not kuralı sürümüne göre dönem raporu satırlarını hesaplar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.AssessmentPlans;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record TermComputation(IReadOnlyList<TermStudentResponse> Students, GradingPolicySnapshot Policy, EffectiveAssessmentPlan Plan);

internal sealed record TermInspection(GradingPolicySnapshot Policy, EffectiveAssessmentPlan Plan, IReadOnlyList<ExamType> IncompleteComponents, IReadOnlyList<TermStudentResponse> Students);

internal sealed class TermReportBuilder(SdsDbContext dbContext, IGradingPolicyReader policies)
{
    public async Task<TermComputation?> ComputeAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var (computation, unavailableReason) = await TryComputeAsync(courseId, cancellationToken);
        if (unavailableReason is not null) throw new InvalidOperationException(unavailableReason);
        return computation;
    }

    public async Task<(TermComputation? Computation, string? UnavailableReason)> TryComputeAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var rules = await LoadCurrentRulesAsync(courseId, cancellationToken);
        if (rules is null) return (null, null);
        var (policy, plan) = rules.Value;
        var data = await LoadAsync(courseId, cancellationToken);
        var missing = plan.Weights.MissingComponents(CompletedTypes(data), data.ProjectGrades.Count > 0);
        if (missing.Count > 0) return (null, $"Dönem değerlendirmesi için şu bileşenlerin sınavı tamamlanmalıdır: {string.Join(", ", missing.Select(ExamTypeCodes.GetDisplayName))}.");
        return (new TermComputation(BuildStudents(data, plan, policy.Thresholds, false), policy, plan), null);
    }

    public async Task<TermInspection?> InspectAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var rules = await LoadCurrentRulesAsync(courseId, cancellationToken);
        if (rules is null) return null;
        var (policy, plan) = rules.Value;
        var data = await LoadAsync(courseId, cancellationToken);
        var incomplete = IncompleteComponents(data, plan.Weights);
        return new TermInspection(policy, plan, incomplete, BuildStudents(data, plan, policy.Thresholds, incomplete.Count > 0));
    }

    public async Task<IReadOnlyList<TermStudentResponse>> ComputeWithAsync(Guid courseId, EffectiveAssessmentPlan plan, GradeThresholds thresholds, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(courseId, cancellationToken);
        return BuildStudents(data, plan, thresholds, IncompleteComponents(data, plan.Weights).Count > 0);
    }

    private async Task<(GradingPolicySnapshot Policy, EffectiveAssessmentPlan Plan)?> LoadCurrentRulesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new { item.TermId, item.Department.FacultyId })
            .SingleOrDefaultAsync(cancellationToken);
        if (course is null) return null;
        var policy = await policies.GetForTermAsync(course.FacultyId, course.TermId, cancellationToken);
        var plan = await new AssessmentPlanReader(dbContext, policies).GetAsync(courseId, policy, cancellationToken);
        return (policy, plan);
    }

    private static List<ExamType> CompletedTypes(CourseExamData data)
    {
        return data.Exams.Where(item => item.Exam.IsCompleted).Select(item => item.Type).Distinct().ToList();
    }

    private static IReadOnlyList<ExamType> IncompleteComponents(CourseExamData data, AssessmentWeights weights)
    {
        var missing = weights.MissingComponents(CompletedTypes(data), data.ProjectGrades.Count > 0);
        var pending = WeightedTypes(weights).Where(type => data.Exams.Any(item => item.Type == type && ComponentScoreCalculator.IsPendingDraft(item.Exam)));
        return missing.Union(pending).ToList();
    }

    public async Task<OutcomeDefinitionNotice?> GetOutcomeNoticeAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var exams = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == courseId && item.Status == ExamStatus.Completed)
            .Select(item => new { item.Id, item.ExamType, item.CreatedAt })
            .ToListAsync(cancellationToken);
        var examIds = exams.Select(item => item.Id).ToList();
        var used = await dbContext.QuestionLearningOutcomes.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamId))
            .Select(item => new { item.ExamId, item.LearningOutcome.SetVersionId, item.LearningOutcome.SetVersion.VersionNo })
            .Distinct()
            .ToListAsync(cancellationToken);
        if (used.Select(item => item.SetVersionId).Distinct().Count() <= 1) return null;
        var entries = exams
            .OrderBy(item => item.ExamType)
            .ThenBy(item => item.CreatedAt)
            .SelectMany(exam => used.Where(item => item.ExamId == exam.Id).Select(item => new TermExamOutcomeVersion(exam.ExamType, item.VersionNo)))
            .Distinct()
            .ToList();
        var list = string.Join(", ", entries.Select(item => $"{ExamTypeCodes.GetDisplayName(item.ExamType)}: sürüm {item.VersionNo}"));
        var message = $"Çıktı tanımı değişti: Bu rapordaki sınavlar farklı öğrenme çıktısı sürümlerini kullanıyor ({list}). Öğrenme çıktısı sonuçları doğrudan karşılaştırılmamalıdır.";
        return new OutcomeDefinitionNotice(message, entries);
    }

    public static TermAnalysisResponse BuildResponse(IReadOnlyCollection<TermStudentResponse> students, AssessmentWeights weights, decimal? passThreshold, AssessmentGroupPlan? groups = null)
    {
        var valid = students.Where(item => item.WeightedScore.HasValue).ToList();
        var scores = valid.Select(item => item.WeightedScore!.Value).ToList();
        var statistics = ClassStatisticsCalculator.Describe(scores);
        var pass = passThreshold.HasValue
            ? ClassStatisticsCalculator.Pass(scores, passThreshold.Value)
            : ClassStatisticsCalculator.PassByLetter(valid.Select(item => item.LetterGrade).ToList());
        var summary = new TermAnalysisSummary(
            students.Count,
            valid.Count,
            statistics.Average,
            pass.Rate,
            Average(students.Select(item => item.MidtermScore)),
            Average(students.Select(item => item.FinalScore)),
            Average(students.Select(item => item.MakeUpScore)),
            valid.Any(item => item.MakeUpScore.HasValue) ? "Bütünleme" : "Final",
            weights.Midterm,
            weights.Final,
            students.Any(item => item.NeverAttended is null) ? null : students.Count(item => item.NeverAttended == true),
            pass.PassedCount,
            AnalysisRounding.Round(statistics.Median),
            AnalysisRounding.Round(statistics.StandardDeviation),
            AnalysisRounding.Round(statistics.Minimum),
            AnalysisRounding.Round(statistics.Maximum),
            passThreshold);
        var letters = students
            .Where(item => item.LetterGrade is not null)
            .GroupBy(item => item.LetterGrade!)
            .Select(item => new TermLetterResponse(item.Key, item.Count()))
            .OrderBy(item => item.Letter)
            .ToList();
        var components = weights.Weighted
            .Select(component => new TermComponentResponse(component, weights.For(component), Average(students.Select(item => ScoreOf(item, component)))))
            .ToList();
        return new TermAnalysisResponse(summary, students, letters, BuildDistribution(valid.Select(item => item.WeightedScore!.Value)), Components: components, Groups: groups is null ? null : new TermGroupInfo(groups.MidtermGroupWeight, groups.FinalGroupWeight));
    }

    public static decimal? ScoreOf(TermStudentResponse student, ExamType component)
    {
        return component switch
        {
            ExamType.Midterm => student.MidtermScore,
            ExamType.Final => student.EffectiveExamScore,
            ExamType.MakeUp => student.MakeUpScore,
            ExamType.Project => student.ProjectScore,
            ExamType.Homework => student.HomeworkScore,
            ExamType.Practice => student.PracticeScore,
            ExamType.Quiz => student.QuizScore,
            _ => null
        };
    }

    private async Task<CourseExamData> LoadAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var exams = await dbContext.Exams.AsNoTracking().Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        var examIds = exams.Select(item => item.Id).ToList();
        var students = await dbContext.ImportedStudents.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamImport.ExamId))
            .Select(item => new { item.ExamImport.ExamId, item.Id, item.StudentNumber, item.FirstName, item.LastName })
            .ToListAsync(cancellationToken);
        var results = (await dbContext.ExamResults.AsNoTracking().Where(item => examIds.Contains(item.ExamId)).ToListAsync(cancellationToken))
            .ToDictionary(item => item.ImportedStudentId);
        foreach (var result in results.Values) CalculationMethod.EnsureSupported(result.MethodVersion);
        var projects = await dbContext.ProjectGradeImports.AsNoTracking().Where(item => examIds.Contains(item.ExamId)).ToListAsync(cancellationToken);
        var studentsByExam = students.ToLookup(item => item.ExamId);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var loaded = new List<LoadedExam>();
        foreach (var exam in exams.OrderByDescending(item => item.CreatedAt))
        {
            var scores = new Dictionary<string, StudentExamScore>(StringComparer.Ordinal);
            var completedAt = new List<DateTime>();
            foreach (var student in studentsByExam[exam.Id])
            {
                var number = student.StudentNumber.Trim();
                names.TryAdd(number, $"{student.FirstName} {student.LastName}".Trim());
                results.TryGetValue(student.Id, out var result);
                if (result?.FinalizedAt is { } finalizedAt) completedAt.Add(finalizedAt);
                var score = result?.Status == GradeStatus.Graded ? result.ReportedScore ?? result.RawScore : null;
                scores.TryAdd(number, new StudentExamScore(score, result?.Status == GradeStatus.Absent));
            }
            var when = completedAt.Count == 0 ? exam.CreatedAt : completedAt.Min();
            loaded.Add(new LoadedExam(exam.ExamType, new ComponentExam(exam.Status == ExamStatus.Completed, when, scores)));
        }
        var numbers = students.ToDictionary(item => item.Id, item => item.StudentNumber.Trim());
        var projectGrades = projects
            .Where(item => numbers.ContainsKey(item.ImportedStudentId))
            .GroupBy(item => numbers[item.ImportedStudentId], StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.ImportedAt).First().ProjectScore, StringComparer.Ordinal);
        return new CourseExamData(loaded, projectGrades, names);
    }

    private static IReadOnlyList<TermStudentResponse> BuildStudents(CourseExamData data, EffectiveAssessmentPlan plan, GradeThresholds thresholds, bool includeEveryStudent)
    {
        var byType = data.Exams.ToLookup(item => item.Type, item => item.Exam);
        var hasProjectExam = byType[ExamType.Project].Any(item => item.IsCompleted || ComponentScoreCalculator.IsPendingDraft(item));
        var weightedExams = WeightedTypes(plan.Weights).SelectMany(type => byType[type]).Where(item => item.IsCompleted).ToList();
        var reported = includeEveryStudent ? data.Names.Keys.ToList() : ReportedNumbers(data, plan.Weights, byType);
        return reported
            .Select(number =>
            {
                decimal? Component(ExamType type) => ComponentScoreCalculator.Combine(byType[type].ToList(), number, plan.CombineRule);
                var midterm = Component(ExamType.Midterm);
                var final = Component(ExamType.Final);
                var makeUp = ComponentScoreCalculator.CombineMakeUp(byType[ExamType.MakeUp].ToList(), number, plan.CombineRule);
                var hasFinalExam = byType[ExamType.Final].Any(item => item.IsCompleted || ComponentScoreCalculator.IsPendingDraft(item));
                var effective = ComponentScoreCalculator.ResolveFinal(final, hasFinalExam, makeUp, plan.MakeUpPolicy).Score;
                var project = hasProjectExam ? Component(ExamType.Project) : data.ProjectGrades.TryGetValue(number, out var imported) ? imported : (decimal?)null;
                var response = new TermStudentResponse(number, data.Names[number], midterm, final, makeUp.Score, effective, null, null, string.Empty, project, Component(ExamType.Homework), Component(ExamType.Practice), Component(ExamType.Quiz));
                var weighted = plan.Weights.WeightedScore(type => ScoreOf(response, type));
                var groupScores = plan.Groups?.GroupScores(type => ScoreOf(response, type));
                return response with
                {
                    MidtermGroupScore = groupScores?.Midterm,
                    FinalGroupScore = groupScores?.Final,
                    WeightedScore = weighted,
                    LetterGrade = GradeLetterCalculator.Calculate(weighted, thresholds),
                    Status = weighted.HasValue ? "Değerlendirildi" : "Eksik veri",
                    NeverAttended = HasNeverAttended(weightedExams, number)
                };
            })
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
    }

    private static IReadOnlyCollection<string> ReportedNumbers(CourseExamData data, AssessmentWeights weights, ILookup<ExamType, ComponentExam> byType)
    {
        var numbers = WeightedTypes(weights)
            .SelectMany(type => byType[type])
            .Where(item => item.IsCompleted)
            .SelectMany(item => item.Students.Keys)
            .ToHashSet(StringComparer.Ordinal);
        if (weights.Project > 0 && !byType[ExamType.Project].Any(item => item.IsCompleted)) numbers.UnionWith(data.ProjectGrades.Keys);
        return numbers;
    }

    private static IReadOnlyList<ExamType> WeightedTypes(AssessmentWeights weights)
    {
        var types = weights.Weighted.ToList();
        if (weights.Final > 0) types.Add(ExamType.MakeUp);
        return types;
    }

    private static bool HasNeverAttended(IReadOnlyCollection<ComponentExam> exams, string number)
    {
        return exams.Count > 0 && exams.All(exam => !exam.Students.TryGetValue(number, out var student) || student.IsAbsent);
    }

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var valid = values.Where(item => item.HasValue).Select(item => item!.Value).ToList();
        return valid.Count == 0 ? null : AnalysisRounding.Round(valid.Average());
    }

    private static IReadOnlyCollection<TermScoreDistributionResponse> BuildDistribution(IEnumerable<decimal> scores)
    {
        var values = scores.ToList();
        var labels = new[] { "0–10", "10–20", "20–30", "30–40", "40–50", "50–60", "60–70", "70–80", "80–90", "90–100" };
        return labels.Select((label, index) => new TermScoreDistributionResponse(label, values.Count(score => index == 9 ? score >= index * 10 && score <= 100 : score >= index * 10 && score < (index + 1) * 10))).ToList();
    }

    private sealed record LoadedExam(ExamType Type, ComponentExam Exam);

    private sealed record CourseExamData(IReadOnlyList<LoadedExam> Exams, IReadOnlyDictionary<string, decimal> ProjectGrades, IReadOnlyDictionary<string, string> Names);
}
