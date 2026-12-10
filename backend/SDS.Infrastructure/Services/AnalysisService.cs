// Sınav sonuçlarını gerçek verilerden analiz eder ve sınav raporunu üretir.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.BookletMapping;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class AnalysisService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : IAnalysisService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<AnalysisResponse?> GetAsync(Guid examId, Guid? studentId, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, cancellationToken);
        if (data is null) return null;
        return Build(data, studentId);
    }

    public async Task<byte[]?> ExportAsync(Guid examId, CancellationToken cancellationToken)
    {
        var file = await ExportAsync(examId, ReportFormat.Xlsx, cancellationToken);
        return file?.Content;
    }

    public async Task<ReportFile?> ExportAsync(Guid examId, ReportFormat format, CancellationToken cancellationToken)
    {
        var data = await LoadAsync(examId, cancellationToken);
        if (data is null) return null;
        var matches = data.Matches.Where(item => item.ImportedStudentId.HasValue).ToDictionary(item => item.ImportedStudentId!.Value);
        var graded = data.Results.Where(item => item.Status == GradeStatus.Graded && item.ReportedScore.HasValue).ToList();
        var responses = BuildQuestions(data, graded, matches).ToDictionary(item => item.Row.QuestionNumber, item => item.Responses);
        var course = await ReportCourseReader.ReadAsync(dbContext, data.Exam.CourseId, cancellationToken);
        var commentary = await ReadCommentaryAsync(data.Exam.Id, cancellationToken);
        var input = new ExamReportInput(
            course,
            Build(data, null),
            data.AnswerKey.Questions
                .OrderBy(item => item.CanonicalQuestionNumber)
                .Select(item => new ReportExamQuestion(item.CanonicalQuestionNumber, item.Points))
                .ToList(),
            responses,
            data.AnswerKey.Booklets.Count,
            data.Exam.ExamDate,
            data.Exam.EvaluationNote,
            ReportCourseReader.Today(),
            commentary);
        return new ReportFile(
            ReportRenderer.Render(ExamReportBuilder.Build(input), format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, course.CourseCode, input.Analysis.General.ExamType, "sinav-analiz-raporu"));
    }

    private async Task<CommentaryReport?> ReadCommentaryAsync(Guid examId, CancellationToken cancellationToken)
    {
        var saved = await dbContext.ExamCommentaries.AsNoTracking().SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        return saved is null ? null : new CommentaryReport(saved.Text, saved.Source != CommentarySource.Manual, saved.ModelName);
    }

    private async Task<AnalysisData?> LoadAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().Include(item => item.Course).SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, exam.CourseId, cancellationToken);
        return await LoadDataAsync(exam, cancellationToken);
    }

    internal async Task<AnalysisResponse> BuildWithoutAccessCheckAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().Include(item => item.Course).SingleAsync(item => item.Id == examId, cancellationToken);
        return Build(await LoadDataAsync(exam, cancellationToken), null);
    }

    internal async Task<ExamReading> ReadWithoutAccessCheckAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().Include(item => item.Course).SingleAsync(item => item.Id == examId, cancellationToken);
        var data = await LoadDataAsync(exam, cancellationToken);
        var matches = data.Matches.Where(item => item.ImportedStudentId.HasValue).ToDictionary(item => item.ImportedStudentId!.Value);
        var graded = data.Results.Where(item => item.Status == GradeStatus.Graded && item.ReportedScore.HasValue).ToList();
        var responses = BuildQuestions(data, graded, matches).ToDictionary(item => item.Row.QuestionNumber, item => item.Responses);
        return new ExamReading(exam.Id, exam.ExamType, exam.ExamDate, exam.EvaluationNote, Build(data, null), responses, studentId => Build(data, studentId).SelectedStudent);
    }

    private async Task<AnalysisData> LoadDataAsync(Exam exam, CancellationToken cancellationToken)
    {
        var examId = exam.Id;
        if (exam.Status != ExamStatus.Completed) throw new InvalidOperationException("Sınav tamamlanmadan analiz raporu görüntülenemez.");
        var answerKey = await dbContext.ExamAnswerKeys.AsNoTracking().Include(item => item.Questions).Include(item => item.Booklets).ThenInclude(item => item.Questions).ThenInclude(item => item.ExamQuestion).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var imports = await dbContext.ExamImports.AsNoTracking().Include(item => item.ImportedStudents).Include(item => item.OpticalExamRecords).SingleOrDefaultAsync(item => item.ExamId == examId, cancellationToken);
        var matches = await dbContext.StudentMatches.AsNoTracking().Include(item => item.OpticalExamRecord).Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var results = await dbContext.ExamResults.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        foreach (var result in results) CalculationMethod.EnsureSupported(result.MethodVersion);
        var outcomes = await dbContext.QuestionLearningOutcomes.AsNoTracking().Include(item => item.LearningOutcome).Include(item => item.ExamQuestion).Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var mappings = await dbContext.BookletQuestionMappings.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        if (answerKey is null || imports is null) throw new InvalidOperationException("Sınav analiz verileri henüz tamamlanmamış.");
        var questionScores = await dbContext.StudentQuestionScores.AsNoTracking().Where(item => item.ExamId == examId).ToListAsync(cancellationToken);
        var policy = await ResolvePolicyAsync(exam, results, cancellationToken);
        var outcomeSet = await LoadOutcomeSetAsync(exam, outcomes, cancellationToken);
        var blankMark = await dbContext.OpticalTemplateVersions.AsNoTracking()
            .Where(item => item.Id == exam.OpticalTemplateVersionId)
            .Select(item => item.BlankMarkChar)
            .SingleAsync(cancellationToken);
        return new AnalysisData(exam, answerKey, imports.ImportedStudents.ToList(), imports.OpticalExamRecords.Where(item => item.IsValid && !item.IsAnswerKey).ToList(), matches, results, outcomes, mappings.ToLookup(item => item.BookletId), questionScores.ToLookup(item => item.ExamQuestionId), policy, outcomeSet, blankMark);
    }

    private async Task<GradingPolicySnapshot> ResolvePolicyAsync(Exam exam, IReadOnlyCollection<ExamResult> results, CancellationToken cancellationToken)
    {
        var finalized = results
            .Where(item => item.FinalizedAt.HasValue)
            .OrderByDescending(item => item.FinalizedAt)
            .FirstOrDefault();
        if (finalized is null) return await policies.GetForCourseAsync(exam.CourseId, cancellationToken);
        var pinned = finalized.GradingPolicyVersionId.HasValue
            ? await policies.GetByIdAsync(finalized.GradingPolicyVersionId.Value, cancellationToken)
            : null;
        return pinned ?? GradingPolicySnapshot.Default(Guid.Empty);
    }

    private async Task<IReadOnlyCollection<LearningOutcome>> LoadOutcomeSetAsync(Exam exam, IReadOnlyCollection<QuestionLearningOutcome> links, CancellationToken cancellationToken)
    {
        var versionId = links.Select(item => (Guid?)item.LearningOutcome.SetVersionId).FirstOrDefault() ?? exam.Course.OutcomeSetVersionId;
        return await dbContext.LearningOutcomes.AsNoTracking()
            .Where(item => item.SetVersionId == versionId)
            .OrderBy(item => item.DisplayOrder)
            .ToListAsync(cancellationToken);
    }

    private static AnalysisResponse Build(AnalysisData data, Guid? selectedStudentId)
    {
        var students = data.Students.ToDictionary(item => item.Id);
        var results = data.Results.ToDictionary(item => item.ImportedStudentId);
        var matches = data.Matches.Where(item => item.ImportedStudentId.HasValue).ToDictionary(item => item.ImportedStudentId!.Value);
        var graded = data.Results.Where(item => item.Status == GradeStatus.Graded && item.ReportedScore.HasValue).ToList();
        var scores = graded.Select(item => item.ReportedScore!.Value).ToList();
        var statistics = ClassStatisticsCalculator.Describe(scores);
        var pass = ClassStatisticsCalculator.Pass(scores, data.Policy.Thresholds.Dc);
        var studentRows = data.Students.Select(student => { results.TryGetValue(student.Id, out var result); var status = result?.Status == GradeStatus.Graded ? "Değerlendirildi" : result?.Status == GradeStatus.Absent ? "Sınava Girmedi" : "Not Girilmedi"; return new AnalysisStudentResponse(student.Id, student.StudentNumber, $"{student.FirstName} {student.LastName}".Trim(), status, result?.AdjustedScore ?? result?.RawScore); }).OrderBy(item => item.StudentNumber, StringComparer.Ordinal).ToList();
        var summary = new AnalysisSummaryResponse(
            data.Students.Count,
            graded.Count,
            statistics.Average,
            statistics.Median,
            statistics.StandardDeviation,
            statistics.Minimum,
            statistics.Maximum,
            AnalysisRounding.Round(pass.Rate),
            data.Policy.Thresholds.Dc,
            graded.Count == 0 ? ItemAnalysisCalculator.InsufficientData : null,
            pass.PassedCount,
            ClassStatisticsCalculator.AverageExcludingLowScores(scores),
            data.Policy.OutcomeSuccessThreshold,
            data.Results.Count(item => item.Status == GradeStatus.Absent));
        var questions = BuildQuestions(data, graded, matches);
        var questionRows = questions.Select(item => item.Row).ToList();
        var responses = questions.ToDictionary(item => item.Row.QuestionNumber, item => item.Responses);
        var choices = BuildChoices(data, graded, matches);
        var outcomeRows = BuildOutcomes(data, questionRows, responses);
        var selected = selectedStudentId.HasValue && students.ContainsKey(selectedStudentId.Value) ? BuildStudentDetail(data, students[selectedStudentId.Value], results.GetValueOrDefault(selectedStudentId.Value), matches.GetValueOrDefault(selectedStudentId.Value)) : null;
        if (selected is not null)
        {
            var studentOutcomes = BuildStudentOutcomes(data, selected.StudentId, results.GetValueOrDefault(selected.StudentId), questionRows, responses);
            selected = selected with { LearningOutcomes = studentOutcomes };
        }
        var letters = graded
            .Select(item => item.FinalizedAt.HasValue ? item.FinalizedLetterGrade! : GradeLetterCalculator.Calculate(item.ReportedScore, data.Policy.Thresholds)!)
            .ToList();
        return new AnalysisResponse(
            summary,
            new AnalysisGeneralResponse(data.Exam.Course.Code, data.Exam.Course.Name, ExamTypeText(data.Exam.ExamType), ExamFormatText(data.Exam.EvaluationType), data.AnswerKey.QuestionCount, data.AnswerKey.MaximumScore),
            studentRows,
            selected,
            BuildDistribution(scores),
            questionRows,
            choices,
            outcomeRows,
            ClassStatisticsCalculator.LetterDistribution(letters),
            ClassStatisticsCalculator.ScoreRanges(scores),
            BuildOpenEndedDistributions(questions));
    }

    private static List<MeasuredQuestion> BuildQuestions(AnalysisData data, IReadOnlyCollection<ExamResult> graded, IReadOnlyDictionary<Guid, StudentMatch> matches)
    {
        var rows = new List<MeasuredQuestion>();
        var numbers = data.Students.ToDictionary(item => item.Id, item => item.StudentNumber);
        foreach (var logical in data.AnswerKey.Questions.OrderBy(item => item.CanonicalQuestionNumber))
        {
            var booklets = data.AnswerKey.Booklets.SelectMany(item => item.Questions.Where(question => question.Status == ExamQuestionStatus.Active && BookletMappingResolver.ReferenceNumber(item, question, data.Mappings) == logical.CanonicalQuestionNumber).Select(question => (item.BookletCode, question))).ToList();
            if (logical.Source == QuestionScoreSource.Manual && logical.Points > 0 && data.AnswerKey.Booklets.All(item => item.Questions.All(question => question.ExamQuestionId != logical.Id)))
            {
                rows.Add(BuildManualQuestion(data, logical, graded, numbers));
                continue;
            }
            if (booklets.Count == 0) continue;
            var responses = new List<ItemResponseInput>();
            foreach (var result in graded)
            {
                if (!matches.TryGetValue(result.ImportedStudentId, out var match) || match.OpticalExamRecord is null) continue;
                var question = booklets
                    .FirstOrDefault(item => item.BookletCode.Equals(match.OpticalExamRecord.BookletType, StringComparison.OrdinalIgnoreCase))
                    .question;
                if (question is null) continue;
                var answer = AnswerAt(match.OpticalExamRecord.Answers, question.DisplayQuestionNumber);
                var isCorrect = IsCorrect(answer, question.AcceptedAnswers);
                var points = question.Points ?? question.ExamQuestion.Points;
                var maximum = points > 0 ? points : 1m;
                var isBlank = !isCorrect && IsBlank(answer, data.BlankMark);
                responses.Add(new ItemResponseInput(
                    result.ImportedStudentId,
                    numbers[result.ImportedStudentId],
                    TotalScore(result),
                    isCorrect ? maximum : 0,
                    maximum,
                    isCorrect,
                    isBlank));
            }
            var item = ItemAnalysisCalculator.Calculate(responses);
            var successRate = AnalysisRounding.Percentage(item.CorrectCount, responses.Count);
            var row = new QuestionAnalysisResponse(logical.CanonicalQuestionNumber, successRate, item.CorrectCount, responses.Count)
            {
                WrongCount = item.WrongCount,
                BlankCount = item.BlankCount,
                CorrectRate = item.CorrectRate,
                WrongRate = item.WrongRate,
                BlankRate = item.BlankRate
            };
            row = row with { Points = logical.Points, MeanPoints = logical.Points > 0 ? item.AverageEarned : null };
            rows.Add(new MeasuredQuestion(WithItemStatistics(row, item), responses));
        }
        return rows;
    }

    private static MeasuredQuestion BuildManualQuestion(AnalysisData data, ExamQuestion question, IReadOnlyCollection<ExamResult> graded, IReadOnlyDictionary<Guid, string> numbers)
    {
        var participants = graded.ToDictionary(item => item.ImportedStudentId);
        var responses = data.QuestionScores[question.Id]
            .Where(item => participants.ContainsKey(item.ImportedStudentId))
            .Select(item => new ItemResponseInput(
                item.ImportedStudentId,
                numbers[item.ImportedStudentId],
                TotalScore(participants[item.ImportedStudentId]),
                item.Points,
                question.Points,
                item.Points == question.Points,
                false))
            .ToList();
        var earned = responses.Select(item => item.Earned).ToList();
        var successRate = earned.Count == 0 ? 0 : AnalysisRounding.Round(earned.Sum() * 100m / (question.Points * earned.Count));
        var average = earned.Count == 0 ? (decimal?)null : AnalysisRounding.Round(earned.Average());
        var item = ItemAnalysisCalculator.Calculate(responses);
        var row = new QuestionAnalysisResponse(question.CanonicalQuestionNumber, successRate, item.CorrectCount, earned.Count, question.Points, average)
        {
            Points = question.Points,
            MeanPoints = average
        };
        return new MeasuredQuestion(WithItemStatistics(row, item), responses);
    }

    private static QuestionAnalysisResponse WithItemStatistics(QuestionAnalysisResponse row, ItemStatistics item)
    {
        return row with
        {
            Difficulty = item.Difficulty,
            DifficultyLevel = item.DifficultyLevel,
            Discrimination = item.Discrimination,
            DiscriminationNote = item.DiscriminationNote
        };
    }

    private static List<OpenEndedDistributionResponse> BuildOpenEndedDistributions(IReadOnlyCollection<MeasuredQuestion> questions)
    {
        return questions
            .Where(item => item.Row.MaximumPoints.HasValue)
            .Select(item => new OpenEndedDistributionResponse(
                item.Row.QuestionNumber,
                item.Row.MaximumPoints!.Value,
                item.Row.ParticipatingCount,
                item.Row.AverageScore,
                ItemAnalysisCalculator.OpenEndedBands(item.Responses.Select(response => response.Earned).ToList(), item.Row.MaximumPoints.Value)))
            .ToList();
    }

    private static List<LearningOutcomeAnalysisResponse> BuildOutcomes(AnalysisData data, IReadOnlyCollection<QuestionAnalysisResponse> questionRows, IReadOnlyDictionary<int, IReadOnlyList<ItemResponseInput>> responses)
    {
        var rows = questionRows.ToDictionary(item => item.QuestionNumber);
        var measured = data.Outcomes
            .GroupBy(item => item.LearningOutcomeId)
            .Select(group =>
            {
                var links = group.OrderBy(item => item.ExamQuestion.CanonicalQuestionNumber).ToList();
                var measures = links.Select(link =>
                {
                    var row = rows.GetValueOrDefault(link.ExamQuestion.CanonicalQuestionNumber);
                    var rate = row is { ParticipatingCount: > 0 } ? row.SuccessRate : (decimal?)null;
                    return new OutcomeQuestionMeasure(link.ExamQuestion.CanonicalQuestionNumber, link.ExamQuestion.Points, link.SharePercent, IsExcluded(data, link, rows), rate);
                }).ToList();
                var breakdown = OutcomeBreakdownCalculator.Calculate(measures);
                var shares = links.Select(item => new OutcomeQuestionShareResponse(item.ExamQuestion.CanonicalQuestionNumber, item.SharePercent)).ToList();
                var studentCount = measures
                    .Where(item => !item.IsExcluded)
                    .SelectMany(item => responses.GetValueOrDefault(item.QuestionNumber) ?? [])
                    .Select(item => item.StudentId)
                    .Distinct()
                    .Count();
                return new LearningOutcomeAnalysisResponse(
                    group.Key,
                    links[0].LearningOutcome.Description,
                    shares.Select(item => item.QuestionNumber).ToList(),
                    breakdown.SuccessRate,
                    breakdown.DistributedPoints,
                    shares,
                    links[0].LearningOutcome.Code,
                    OutcomeBreakdownCalculator.Status(links.Count, breakdown.RoundedSuccessRate, data.Policy.OutcomeSuccessThreshold),
                    breakdown.MeasuringQuestionCount,
                    studentCount,
                    breakdown.RoundedSuccessRate,
                    breakdown.Contributions);
            })
            .ToList();
        var linkedIds = measured.Select(item => item.Id).ToHashSet();
        var unmeasured = data.OutcomeSet
            .Where(item => !linkedIds.Contains(item.Id))
            .Select(item => new LearningOutcomeAnalysisResponse(item.Id, item.Description, [], null, 0, [], item.Code, OutcomeBreakdownCalculator.NotMeasured, Contributions: []));
        return measured
            .Concat(unmeasured)
            .OrderBy(item => item.Description, StringComparer.CurrentCulture)
            .ToList();
    }

    private static List<StudentOutcomeResponse> BuildStudentOutcomes(AnalysisData data, Guid studentId, ExamResult? result, IReadOnlyCollection<QuestionAnalysisResponse> questionRows, IReadOnlyDictionary<int, IReadOnlyList<ItemResponseInput>> responses)
    {
        if (result?.Status != GradeStatus.Graded) return [];
        var rows = questionRows.ToDictionary(item => item.QuestionNumber);
        var links = data.Outcomes.ToLookup(item => item.LearningOutcomeId);
        return data.OutcomeSet
            .Select(outcome =>
            {
                var measures = links[outcome.Id]
                    .OrderBy(item => item.ExamQuestion.CanonicalQuestionNumber)
                    .Select(link =>
                    {
                        var number = link.ExamQuestion.CanonicalQuestionNumber;
                        var response = responses.GetValueOrDefault(number)?.FirstOrDefault(item => item.StudentId == studentId);
                        var rate = response is { Maximum: > 0 } ? response.Earned * 100m / response.Maximum : (decimal?)null;
                        return new OutcomeQuestionMeasure(number, link.ExamQuestion.Points, link.SharePercent, IsExcluded(data, link, rows), rate);
                    })
                    .ToList();
                var breakdown = OutcomeBreakdownCalculator.Calculate(measures);
                var status = OutcomeBreakdownCalculator.Status(measures.Count, breakdown.RoundedSuccessRate, data.Policy.OutcomeSuccessThreshold);
                return new StudentOutcomeResponse(outcome.Id, outcome.Code, outcome.Description, breakdown.RoundedSuccessRate, status, breakdown.Contributions);
            })
            .ToList();
    }

    private static bool IsExcluded(AnalysisData data, QuestionLearningOutcome link, IReadOnlyDictionary<int, QuestionAnalysisResponse> rows)
    {
        return data.AnswerKey.Booklets.Count > 0
            ? !rows.ContainsKey(link.ExamQuestion.CanonicalQuestionNumber)
            : link.ExamQuestion.Status == ExamQuestionStatus.Cancelled;
    }

    private static IReadOnlyCollection<ChoiceDistributionResponse> BuildChoices(AnalysisData data, IReadOnlyCollection<ExamResult> graded, IReadOnlyDictionary<Guid, StudentMatch> matches)
    {
        if (data.AnswerKey.Booklets.Count == 0) return [];
        var numbers = data.Students.ToDictionary(item => item.Id, item => item.StudentNumber);
        var referenceCode = BookletMappingResolver.ReferenceBookletCode(data.AnswerKey.Booklets.ToList());
        var entries = data.AnswerKey.Booklets
            .SelectMany(booklet => booklet.Questions.Select(question => new ChoiceEntry(
                booklet,
                question,
                BookletMappingResolver.ReferenceNumber(booklet, question, data.Mappings),
                BookletMappingResolver.ChoiceMap(booklet, question, data.Mappings))))
            .GroupBy(item => item.ReferenceNumber)
            .OrderBy(group => group.Key);
        var output = new List<ChoiceDistributionResponse>();
        foreach (var group in entries)
        {
            var merged = new List<ItemResponseInput>();
            var breakdown = new List<BookletChoiceBreakdownResponse>();
            foreach (var entry in group.OrderBy(item => item.Booklet.BookletCode == referenceCode ? 0 : 1).ThenBy(item => item.Booklet.BookletCode))
            {
                var own = SelectedResponses(graded, matches, numbers, entry.Booklet, entry.Question, null);
                merged.AddRange(SelectedResponses(graded, matches, numbers, entry.Booklet, entry.Question, entry.Map));
                var ownChoices = ChoiceRows(own, SplitAccepted(entry.Question.AcceptedAnswers), entry.Question.Status == ExamQuestionStatus.Cancelled, out _);
                breakdown.Add(new BookletChoiceBreakdownResponse(entry.Booklet.BookletCode, entry.Question.DisplayQuestionNumber, ownChoices, own.Count(item => string.IsNullOrWhiteSpace(item.Choice)), own.Count));
            }

            var anchor = group.FirstOrDefault(item => item.Booklet.BookletCode == referenceCode) ?? group.First();
            var accepted = ChoiceMapping.TranslateAccepted(SplitAccepted(anchor.Question.AcceptedAnswers), anchor.Booklet.BookletCode == referenceCode ? null : anchor.Map);
            var isCancelled = group.All(item => item.Question.Status == ExamQuestionStatus.Cancelled);
            var choices = ChoiceRows(merged, accepted, isCancelled, out var groups);
            output.Add(new ChoiceDistributionResponse(
                group.Key,
                referenceCode,
                choices,
                merged.Count(item => string.IsNullOrWhiteSpace(item.Choice)),
                merged.Count,
                groups?.Upper.Count,
                !isCancelled && groups is null ? ItemAnalysisCalculator.InsufficientData : null,
                breakdown));
        }

        return output;
    }

    private static List<ItemResponseInput> SelectedResponses(
        IReadOnlyCollection<ExamResult> graded,
        IReadOnlyDictionary<Guid, StudentMatch> matches,
        IReadOnlyDictionary<Guid, string> numbers,
        ExamBooklet booklet,
        BookletQuestion question,
        IReadOnlyDictionary<char, char>? map)
    {
        return graded
            .Where(result => matches.TryGetValue(result.ImportedStudentId, out var match)
                && match.OpticalExamRecord is not null
                && match.OpticalExamRecord.BookletType.Equals(booklet.BookletCode, StringComparison.OrdinalIgnoreCase))
            .Select(result => new ItemResponseInput(
                result.ImportedStudentId,
                numbers[result.ImportedStudentId],
                TotalScore(result),
                0,
                0,
                false,
                false,
                ChoiceMapping.Translate(AnswerAt(matches[result.ImportedStudentId].OpticalExamRecord!.Answers, question.DisplayQuestionNumber), map)))
            .ToList();
    }

    private static List<ChoiceResponse> ChoiceRows(IReadOnlyCollection<ItemResponseInput> selected, IReadOnlyCollection<string> accepted, bool isCancelled, out ItemGroups? groups)
    {
        groups = isCancelled ? null : ItemAnalysisCalculator.Groups(selected);
        var upperLower = groups;
        return ChoiceMapping.Letters
            .Select(letter => letter.ToString())
            .Select(option =>
            {
                var count = selected.Count(item => item.Choice == option);
                var isCorrect = accepted.Contains(option, StringComparer.OrdinalIgnoreCase);
                var upper = upperLower?.Upper.Count(item => item.Choice == option);
                var lower = upperLower?.Lower.Count(item => item.Choice == option);
                var isNonFunctional = !isCancelled && ItemAnalysisCalculator.IsNonFunctional(isCorrect, count, selected.Count);
                return new ChoiceResponse(
                    option,
                    count,
                    AnalysisRounding.Percentage(count, selected.Count),
                    isCorrect,
                    upper,
                    lower,
                    isNonFunctional,
                    ItemAnalysisCalculator.NeedsReview(isCorrect, upper, lower));
            })
            .ToList();
    }

    private static string[] SplitAccepted(string accepted)
    {
        return accepted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private sealed record ChoiceEntry(ExamBooklet Booklet, BookletQuestion Question, int ReferenceNumber, IReadOnlyDictionary<char, char>? Map);

    private static AnalysisStudentDetailResponse BuildStudentDetail(AnalysisData data, ImportedStudent student, ExamResult? result, StudentMatch? match)
    {
        var detail = BuildOpticalStudentDetail(data, student, result, match);
        var manualQuestions = MixedExamState.ManualQuestions(data.AnswerKey);
        if (data.Exam.EvaluationType == EvaluationType.MultipleChoice || manualQuestions.Count == 0) return detail;
        var cells = manualQuestions.Select(question => new StudentManualQuestionResponse(question.CanonicalQuestionNumber, data.QuestionScores[question.Id].Where(item => item.ImportedStudentId == student.Id).Select(item => (decimal?)item.Points).SingleOrDefault(), question.Points)).ToList();
        detail = detail with { ManualQuestions = cells };
        if (data.Exam.EvaluationType != EvaluationType.Mixed || result?.Status != GradeStatus.Graded) return detail;
        return detail with
        {
            Status = "Değerlendirildi",
            RawScore = result.RawScore,
            AdjustedScore = result.ReportedScore,
            OpticalScore = result.RawScore - result.ManualScore,
            ManualScore = result.ManualScore
        };
    }

    private static AnalysisStudentDetailResponse BuildOpticalStudentDetail(AnalysisData data, ImportedStudent student, ExamResult? result, StudentMatch? match)
    {
        if (data.Exam.EvaluationType == EvaluationType.OpenEnded)
        {
            var openEndedStatus = result?.Status == GradeStatus.Graded ? "Değerlendirildi" : result?.Status == GradeStatus.Absent ? "Sınava Girmedi" : "Not Girilmedi";
            return new AnalysisStudentDetailResponse(student.Id, student.StudentNumber, $"{student.FirstName} {student.LastName}".Trim(), openEndedStatus, null, result?.RawScore, result?.ReportedScore, 0, 0, 0, []);
        }
        if (result?.Status != GradeStatus.Graded || match?.OpticalExamRecord is null) return new AnalysisStudentDetailResponse(student.Id, student.StudentNumber, $"{student.FirstName} {student.LastName}".Trim(), "Sınava Girmedi", null, null, null, 0, 0, 0, []);
        var booklet = data.AnswerKey.Booklets.FirstOrDefault(item => item.BookletCode.Equals(match.OpticalExamRecord.BookletType, StringComparison.OrdinalIgnoreCase));
        var questions = booklet?.Questions.OrderBy(item => item.DisplayQuestionNumber).Select(item => { var answer = AnswerAt(match.OpticalExamRecord!.Answers, item.DisplayQuestionNumber); return new StudentQuestionResponse(BookletMappingResolver.ReferenceNumber(booklet, item, data.Mappings), string.IsNullOrWhiteSpace(answer) ? "Boş" : answer, item.AcceptedAnswers, IsCorrect(answer, item.AcceptedAnswers), string.IsNullOrWhiteSpace(answer), item.DisplayQuestionNumber, item.Status == ExamQuestionStatus.Cancelled); }).ToList() ?? [];
        return new AnalysisStudentDetailResponse(student.Id, student.StudentNumber, $"{student.FirstName} {student.LastName}".Trim(), "Değerlendirildi", booklet?.BookletCode, result.RawScore, result.ReportedScore, questions.Count(item => item.IsCorrect), questions.Count(item => !item.IsCorrect && !item.IsBlank), questions.Count(item => item.IsBlank), questions);
    }

    private static IReadOnlyCollection<ScoreDistributionResponse> BuildDistribution(IReadOnlyCollection<decimal> scores) => Enumerable.Range(0, 10).Select(index => { var lower = index * 10; var upper = lower + 10; return new ScoreDistributionResponse($"{lower}–{upper}", scores.Count(score => index == 9 ? score >= lower && score <= upper : score >= lower && score < upper)); }).ToList();
    private static decimal TotalScore(ExamResult result) => result.RawScore ?? result.ReportedScore ?? 0;
    private static bool IsBlank(string answer, char blankMark) => string.IsNullOrWhiteSpace(answer) || answer.Length == 1 && answer[0] == char.ToUpperInvariant(blankMark);
    private static string AnswerAt(string answers, int number) => number > 0 && number <= answers.Length ? answers[number - 1].ToString().Trim().ToUpperInvariant() : string.Empty;
    private static bool IsCorrect(string answer, string accepted) => !string.IsNullOrWhiteSpace(answer) && accepted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(answer, StringComparer.OrdinalIgnoreCase);
    private static string ExamFormatText(EvaluationType type) => type switch { EvaluationType.MultipleChoice => "Çoktan Seçmeli", EvaluationType.OpenEnded => "Açık Uçlu", EvaluationType.Mixed => "Karma", _ => type.ToString() };
    private static string ExamTypeText(ExamType type) => ExamTypeCodes.GetDisplayName(type);
    private sealed record AnalysisData(Exam Exam, ExamAnswerKey AnswerKey, IReadOnlyCollection<ImportedStudent> Students, IReadOnlyCollection<OpticalExamRecord> OpticalRecords, IReadOnlyCollection<StudentMatch> Matches, IReadOnlyCollection<ExamResult> Results, IReadOnlyCollection<QuestionLearningOutcome> Outcomes, ILookup<Guid, BookletQuestionMapping> Mappings, ILookup<Guid, StudentQuestionScore> QuestionScores, GradingPolicySnapshot Policy, IReadOnlyCollection<LearningOutcome> OutcomeSet, char BlankMark);

    private sealed record MeasuredQuestion(QuestionAnalysisResponse Row, IReadOnlyList<ItemResponseInput> Responses);
}
