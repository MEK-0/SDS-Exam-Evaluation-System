// Ders raporlarının ortak verisini sınav analizi ve dönem karşılaştırmasıyla aynı hesaplardan okur; erişim kontrolü çağıranındır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record CourseHeading(Guid CourseId, string Code, string Name, string TermName, TermStatus TermStatus);

internal sealed class CourseReportReader(SdsDbContext dbContext, AnalysisService analysis, IGradingPolicyReader policies)
{
    private const string NoGradedStudentMessage = "Notlandırılmış öğrenci bulunmuyor.";
    private const string NoQuestionScoreMessage = "Bu sınavda soru bazında puan girilmemiş.";
    private const string CancelledNote = "İptal";

    public async Task<CourseHeading> ReadHeadingAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => new { item.Code, item.Name, Year = item.Term.AcademicYear.Name, item.Term.Season, item.Term.Status })
            .SingleAsync(cancellationToken);
        var termName = $"{course.Year} {(course.Season == TermSeason.Fall ? "Güz" : "Bahar")}";
        return new CourseHeading(courseId, course.Code, course.Name, termName, course.Status);
    }

    public async Task<IReadOnlyList<ExamReading>> ReadCompletedExamsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var exams = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == courseId && item.Status == ExamStatus.Completed)
            .Select(item => new { item.Id, item.ExamType, item.CreatedAt })
            .ToListAsync(cancellationToken);
        var readings = new List<ExamReading>();
        foreach (var exam in exams.OrderBy(item => item.ExamType).ThenBy(item => item.CreatedAt))
        {
            readings.Add(await analysis.ReadWithoutAccessCheckAsync(exam.Id, cancellationToken));
        }
        return readings;
    }

    public async Task<decimal> ReadOutcomeThresholdAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var pinnedId = await dbContext.CourseTermFreezes.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .Select(item => item.GradingPolicyVersionId)
            .SingleOrDefaultAsync(cancellationToken);
        var pinned = pinnedId.HasValue ? await policies.GetByIdAsync(pinnedId.Value, cancellationToken) : null;
        var policy = pinned ?? await policies.GetForCourseAsync(courseId, cancellationToken);
        return policy.OutcomeSuccessThreshold;
    }

    public async Task<CourseOutcomeReportResponse> BuildOutcomesAsync(CourseHeading course, IReadOnlyList<ExamReading> readings, CancellationToken cancellationToken)
    {
        var threshold = await ReadOutcomeThresholdAsync(course.CourseId, cancellationToken);
        var combined = TermComparisonCalculator
            .CombineOutcomes(readings.SelectMany(item => OutcomeMeasures.From(item.Overview)).ToList())
            .ToDictionary(item => item.OutcomeId);
        var definitions = await ReadDefinitionsAsync(course.CourseId, readings, cancellationToken);
        var lines = definitions
            .Select(definition =>
            {
                var questions = MeasuringQuestions(readings, definition.OutcomeId);
                var value = combined.GetValueOrDefault(definition.OutcomeId);
                return new CourseOutcomeLine(
                    definition.OutcomeId,
                    definition.Code,
                    definition.VersionNo,
                    definition.Description,
                    value?.SuccessRate,
                    value?.EarnedPoints ?? 0,
                    value?.DistributedPoints ?? 0,
                    OutcomeBreakdownCalculator.Status(questions.Count, value?.SuccessRate, threshold),
                    questions);
            })
            .ToList();
        var notice = await new TermReportBuilder(dbContext, policies).GetOutcomeNoticeAsync(course.CourseId, cancellationToken);
        return new CourseOutcomeReportResponse(course.CourseId, course.Code, course.Name, course.TermName, threshold, lines, notice?.Message);
    }

    public async Task<IReadOnlyList<ComparisonOutcome>> ReadDefinitionsAsync(Guid courseId, IReadOnlyList<ExamReading> readings, CancellationToken cancellationToken)
    {
        var usedIds = readings
            .SelectMany(item => item.Overview.LearningOutcomes)
            .Where(item => item.Shares.Count > 0)
            .Select(item => item.Id)
            .Distinct()
            .ToList();
        var setId = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => item.OutcomeSetVersionId)
            .SingleAsync(cancellationToken);
        var outcomes = await dbContext.LearningOutcomes.AsNoTracking()
            .Where(item => item.SetVersionId == setId || usedIds.Contains(item.Id))
            .Select(item => new ComparisonOutcome(item.Id, item.Code, item.SetVersion.VersionNo, item.Description, item.DisplayOrder))
            .ToListAsync(cancellationToken);
        return outcomes
            .OrderBy(item => item.VersionNo)
            .ThenBy(item => item.DisplayOrder)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToList();
    }

    public static SamplePapersResponse BuildSamplePapers(CourseHeading course, ExamReading reading, int perGroup = SamplePaperSelector.DefaultPerGroup)
    {
        var students = reading.Overview.Students.ToDictionary(item => item.StudentId);
        var candidates = reading.Overview.Students
            .Where(item => item.Status == "Değerlendirildi" && item.Score.HasValue)
            .Select(item => new SampleCandidate(item.StudentId, item.StudentNumber, item.Score!.Value))
            .ToList();
        var papers = SamplePaperSelector.Select(candidates, perGroup)
            .Select(selection =>
            {
                var candidate = selection.Candidate;
                var detail = reading.Detail(candidate.StudentId);
                return new SamplePaper(
                    selection.Level,
                    candidate.StudentNumber,
                    students[candidate.StudentId].StudentName,
                    detail?.BookletCode,
                    candidate.Score,
                    Answers(reading, detail),
                    detail?.OpticalScore ?? detail?.RawScore);
            })
            .ToList();
        var message = papers.Count == 0
            ? NoGradedStudentMessage
            : papers.All(item => item.Answers.Count == 0) ? NoQuestionScoreMessage : null;
        return new SamplePapersResponse(
            reading.ExamId,
            course.CourseId,
            course.Code,
            course.Name,
            reading.ExamType,
            ExamTypeCodes.GetDisplayName(reading.ExamType),
            reading.ExamDate,
            papers,
            message,
            perGroup,
            candidates.Count > 0 && SamplePaperSelector.IsShort(candidates.Count, perGroup)
                ? SamplePaperSelector.ShortageMessage(candidates.Count, perGroup)
                : null);
    }

    public async Task<IReadOnlyList<StudentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> courseIds, CancellationToken cancellationToken)
    {
        var examIds = await dbContext.Exams.AsNoTracking()
            .Where(item => courseIds.Contains(item.CourseId))
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        var imported = await dbContext.ImportedStudents.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamImport.ExamId))
            .Select(item => new StudentIdentity(item.StudentNumber, item.FirstName, item.LastName))
            .ToListAsync(cancellationToken);
        var frozen = await dbContext.TermResults.AsNoTracking()
            .Where(item => courseIds.Contains(item.CourseId))
            .Select(item => new StudentIdentity(item.StudentNumber, item.StudentName, string.Empty))
            .ToListAsync(cancellationToken);
        return imported.Concat(frozen).Distinct().ToList();
    }

    private static List<OutcomeMeasuringQuestion> MeasuringQuestions(IReadOnlyList<ExamReading> readings, Guid outcomeId)
    {
        return readings
            .SelectMany(reading => reading.Overview.LearningOutcomes
                .Where(item => item.Id == outcomeId)
                .SelectMany(item => item.Contributions ?? [])
                .Select(item => new OutcomeMeasuringQuestion(
                    reading.ExamId,
                    reading.ExamType,
                    ExamTypeCodes.GetDisplayName(reading.ExamType),
                    item.QuestionNumber,
                    item.Points,
                    item.SharePercent,
                    item.IsExcluded,
                    item.SuccessRate)))
            .ToList();
    }

    private static List<SampleAnswer> Answers(ExamReading reading, AnalysisStudentDetailResponse? detail)
    {
        if (detail is null) return [];
        var answers = detail.Questions
            .Select(question =>
            {
                var response = reading.Responses.GetValueOrDefault(question.QuestionNumber)?.FirstOrDefault(item => item.StudentId == detail.StudentId);
                return new SampleAnswer(
                    question.QuestionNumber,
                    question.StudentAnswer,
                    question.AcceptedAnswer,
                    response?.Earned,
                    response?.Maximum,
                    response is null ? CancelledNote : null,
                    question.DisplayNumber,
                    question.IsCorrect,
                    question.IsBlank,
                    question.IsCancelled);
            })
            .ToList();
        answers.AddRange((detail.ManualQuestions ?? [])
            .Select(item => new SampleAnswer(item.QuestionNumber, null, null, item.Points, item.MaximumPoints, "Açık uçlu")));
        return answers.OrderBy(item => item.QuestionNumber).ToList();
    }
}
