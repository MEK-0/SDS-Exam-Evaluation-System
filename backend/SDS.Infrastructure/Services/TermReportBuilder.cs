// Dersin vize, final ve bütünleme sonuçlarından, dönemin not kuralı sürümüyle dönem raporu satırlarını hesaplar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record TermComputation(IReadOnlyList<TermStudentResponse> Students, GradingPolicySnapshot Policy);

internal sealed class TermReportBuilder(SdsDbContext dbContext, IGradingPolicyReader policies)
{
    public async Task<TermComputation?> ComputeAsync(Guid courseId, bool throwWhenUnavailable, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new { item.TermId, item.Department.FacultyId })
            .SingleOrDefaultAsync(cancellationToken);
        if (course is null) return null;
        var selected = await SelectExamsAsync(courseId, cancellationToken);
        if (!InfrastructureServiceSupport.IsTermEvaluationAvailable(selected.Keys.Select(type => (type, ExamStatus.Completed))))
        {
            if (throwWhenUnavailable) throw new InvalidOperationException("Dönem değerlendirmesi için vize ile final ya da bütünleme sınavının tamamlanmış olması gerekir.");
            return null;
        }
        var records = new Dictionary<ExamType, IReadOnlyCollection<TermRecord>>();
        foreach (var pair in selected) records[pair.Key] = await LoadRecordsAsync(pair.Value.Id, cancellationToken);
        var policy = await policies.GetForTermAsync(course.FacultyId, course.TermId, cancellationToken);
        return new TermComputation(BuildStudents(records, policy), policy);
    }

    public async Task<OutcomeDefinitionNotice?> GetOutcomeNoticeAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var selected = await SelectExamsAsync(courseId, cancellationToken);
        var examIds = selected.Values.Select(item => item.Id).ToList();
        var used = await dbContext.QuestionLearningOutcomes.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamId))
            .Select(item => new { item.ExamId, item.LearningOutcome.SetVersionId, item.LearningOutcome.SetVersion.VersionNo })
            .Distinct()
            .ToListAsync(cancellationToken);
        if (used.Select(item => item.SetVersionId).Distinct().Count() <= 1) return null;
        var exams = selected.Values
            .OrderBy(item => item.ExamType)
            .SelectMany(exam => used.Where(item => item.ExamId == exam.Id).Select(item => new TermExamOutcomeVersion(exam.ExamType, item.VersionNo)))
            .ToList();
        var list = string.Join(", ", exams.Select(item => $"{ExamTypeText(item.ExamType)}: sürüm {item.VersionNo}"));
        var message = $"Çıktı tanımı değişti: Bu rapordaki sınavlar farklı öğrenme çıktısı sürümlerini kullanıyor ({list}). Öğrenme çıktısı sonuçları doğrudan karşılaştırılmamalıdır.";
        return new OutcomeDefinitionNotice(message, exams);
    }

    private async Task<Dictionary<ExamType, Exam>> SelectExamsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var exams = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == courseId && item.Status == ExamStatus.Completed)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        var selected = new Dictionary<ExamType, Exam>();
        foreach (var exam in exams.Where(item => !selected.ContainsKey(item.ExamType))) selected[exam.ExamType] = exam;
        return selected;
    }

    private static string ExamTypeText(ExamType type)
    {
        return type switch { ExamType.Midterm => "Vize", ExamType.Final => "Final", ExamType.MakeUp => "Bütünleme", _ => type.ToString() };
    }

    public static TermAnalysisResponse BuildResponse(IReadOnlyCollection<TermStudentResponse> students, decimal midtermWeight, decimal finalWeight)
    {
        var valid = students.Where(item => item.WeightedScore.HasValue).ToList();
        var summary = new TermAnalysisSummary(
            students.Count,
            valid.Count,
            valid.Count == 0 ? null : valid.Average(item => item.WeightedScore!.Value),
            valid.Count == 0 ? null : valid.Count(item => item.WeightedScore >= 50) * 100m / valid.Count,
            Average(students.Select(item => item.MidtermScore)),
            Average(students.Select(item => item.FinalScore)),
            Average(students.Select(item => item.MakeUpScore)),
            valid.Any(item => item.MakeUpScore.HasValue) ? "Bütünleme" : "Final",
            midtermWeight,
            finalWeight);
        var letters = students
            .Where(item => item.LetterGrade is not null)
            .GroupBy(item => item.LetterGrade!)
            .Select(item => new TermLetterResponse(item.Key, item.Count()))
            .OrderBy(item => item.Letter)
            .ToList();
        return new TermAnalysisResponse(summary, students, letters, BuildDistribution(valid.Select(item => item.WeightedScore!.Value)));
    }

    private async Task<IReadOnlyCollection<TermRecord>> LoadRecordsAsync(Guid examId, CancellationToken cancellationToken)
    {
        var students = await dbContext.ExamImports.AsNoTracking().Where(item => item.ExamId == examId).SelectMany(item => item.ImportedStudents).ToListAsync(cancellationToken);
        var results = await dbContext.ExamResults.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        return students.Select(student =>
        {
            var result = results.SingleOrDefault(item => item.ImportedStudentId == student.Id);
            var score = result?.Status == GradeStatus.Graded ? result.ReportedScore ?? result.RawScore : null;
            return new TermRecord(student.StudentNumber.Trim(), $"{student.FirstName} {student.LastName}".Trim(), score);
        }).ToList();
    }

    private static IReadOnlyList<TermStudentResponse> BuildStudents(Dictionary<ExamType, IReadOnlyCollection<TermRecord>> records, GradingPolicySnapshot policy)
    {
        return records.Values
            .SelectMany(item => item)
            .GroupBy(item => item.Number, StringComparer.Ordinal)
            .Select(group =>
            {
                var midterm = GetScore(records, ExamType.Midterm, group.Key);
                var final = GetScore(records, ExamType.Final, group.Key);
                var makeUp = GetScore(records, ExamType.MakeUp, group.Key);
                var calculated = TermAnalysisCalculator.Calculate(midterm, final, makeUp, policy.MidtermWeight, policy.FinalWeight, policy.MakeUpPolicy);
                var letter = GradeLetterCalculator.Calculate(calculated.Weighted, policy.Thresholds);
                return new TermStudentResponse(group.Key, group.First().Name, midterm, final, makeUp, calculated.Effective, calculated.Weighted, letter, calculated.Weighted.HasValue ? "Değerlendirildi" : "Eksik veri");
            })
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .ToList();
    }

    private static decimal? GetScore(Dictionary<ExamType, IReadOnlyCollection<TermRecord>> records, ExamType type, string number)
    {
        return records.TryGetValue(type, out var rows) ? rows.FirstOrDefault(item => item.Number == number)?.Score : null;
    }

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var valid = values.Where(item => item.HasValue).Select(item => item!.Value).ToList();
        return valid.Count == 0 ? null : decimal.Round(valid.Average(), 2);
    }

    private static IReadOnlyCollection<TermScoreDistributionResponse> BuildDistribution(IEnumerable<decimal> scores)
    {
        var values = scores.ToList();
        var labels = new[] { "0–10", "10–20", "20–30", "30–40", "40–50", "50–60", "60–70", "70–80", "80–90", "90–100" };
        return labels.Select((label, index) => new TermScoreDistributionResponse(label, values.Count(score => index == 9 ? score >= index * 10 && score <= 100 : score >= index * 10 && score < (index + 1) * 10))).ToList();
    }

    private sealed record TermRecord(string Number, string Name, decimal? Score);
}
