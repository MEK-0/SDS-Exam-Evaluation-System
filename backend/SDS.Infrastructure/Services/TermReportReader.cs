// Dönem raporunu okur: kapanmış dönemde sabitlenmiş sonuçları, aksi halde güncel hesabı verir; erişim kontrolü çağıranındır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record TermReportReading(TermAnalysisResponse? Response, string? UnavailableReason);

internal sealed class TermReportReader(SdsDbContext dbContext, IGradingPolicyReader policies)
{
    public async Task<TermReportReading?> ReadAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking().Include(item => item.Term).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        var builder = new TermReportBuilder(dbContext, policies);
        if (course.Term.Status != TermStatus.Open)
        {
            var frozen = await ReadFrozenAsync(courseId, cancellationToken);
            if (frozen is not null) return new TermReportReading(frozen with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) }, null);
        }
        var (computation, unavailableReason) = await builder.TryComputeAsync(courseId, cancellationToken);
        if (unavailableReason is not null) return new TermReportReading(null, unavailableReason);
        if (computation is null) return null;
        var response = TermReportBuilder.BuildResponse(computation.Students, computation.Plan.Weights, computation.Policy.Thresholds.Dc, computation.Plan.Groups);
        var notice = course.Term.Status == TermStatus.Open ? null : "Sabitlenmemiş: Bu dersin sonuçları dönem kapanışında sabitlenmemiş; güncel kurallarla hesaplanmıştır.";
        return new TermReportReading(response with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken), FreezeNotice = notice }, null);
    }

    private async Task<TermAnalysisResponse?> ReadFrozenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TermResults.AsNoTracking().Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        var freeze = await dbContext.CourseTermFreezes.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        if (freeze is null && rows.Count == 0) return null;
        var methodVersion = freeze?.MethodVersion ?? rows[0].MethodVersion;
        CalculationMethod.EnsureSupported(methodVersion);
        foreach (var row in rows) CalculationMethod.EnsureSupported(row.MethodVersion);
        var students = rows
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .Select(item => new TermStudentResponse(item.StudentNumber, item.StudentName, item.MidtermScore, item.FinalScore, item.MakeUpScore, item.EffectiveExamScore, item.WeightedScore, item.LetterGrade, item.WeightedScore.HasValue ? "Değerlendirildi" : "Eksik veri", item.ProjectScore, item.HomeworkScore, item.PracticeScore, item.QuizScore, item.NeverAttended))
            .ToList();
        var weights = rows.Count > 0
            ? new AssessmentWeights(rows[0].MidtermWeight, rows[0].FinalWeight, rows[0].ProjectWeight, rows[0].HomeworkWeight, rows[0].PracticeWeight, rows[0].QuizWeight)
            : new AssessmentWeights(freeze!.MidtermWeight, freeze.FinalWeight, freeze.ProjectWeight, freeze.HomeworkWeight, freeze.PracticeWeight, freeze.QuizWeight);
        var passThreshold = rows.Count > 0 ? rows[0].PassThreshold : freeze!.PassThreshold;
        return TermReportBuilder.BuildResponse(students, weights, passThreshold) with
        {
            IsFrozen = true,
            MethodVersion = methodVersion,
            FreezeNotice = DescribeFreeze(methodVersion, freeze?.IncompleteComponents)
        };
    }

    private static string DescribeFreeze(int methodVersion, string? incompleteComponents)
    {
        var notice = $"Sonuçlar sabitlenmiştir (hesaplama yöntemi sürümü {methodVersion}).";
        if (string.IsNullOrEmpty(incompleteComponents)) return notice;
        var names = incompleteComponents.Split(',').Select(item => ExamTypeCodes.GetDisplayName(Enum.Parse<ExamType>(item)));
        return $"{notice} Eksik veriyle sabitlenen bileşenler: {string.Join(", ", names)}.";
    }
}
