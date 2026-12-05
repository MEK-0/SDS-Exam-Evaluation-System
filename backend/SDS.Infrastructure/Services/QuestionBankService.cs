// Yetkili katalog derslerinin tamamlanmış sınav sorularını onaylı metin ve sınav analizi madde değerleriyle sunar.
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.GradingPolicies;
using SDS.Application.QuestionBank;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class QuestionBankService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : IQuestionBankService
{
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<QuestionBankResponse?> GetAsync(QuestionBankQuery query, CancellationToken cancellationToken)
    {
        var readable = (await accessPolicy.GetReadableCatalogCourseIdsAsync(cancellationToken)).ToList();
        if (query.CatalogCourseId.HasValue && !readable.Contains(query.CatalogCourseId.Value)) return null;
        var exams = await LoadExamsAsync(readable, cancellationToken);
        var courses = exams
            .GroupBy(item => item.CatalogCourseId)
            .Select(group => new QuestionBankCourse(group.Key, group.First().CourseCode, group.First().CourseName))
            .OrderBy(item => item.Code, StringComparer.Ordinal)
            .ToList();
        var selectedExams = exams.Where(item => !query.CatalogCourseId.HasValue || item.CatalogCourseId == query.CatalogCourseId.Value).ToList();
        var entries = await LoadEntriesAsync(selectedExams, cancellationToken);
        var statistics = new Dictionary<Guid, IReadOnlyDictionary<int, QuestionAnalysisResponse>>();
        var filtered = Filter(entries, query);
        if (query.DifficultyLevel.HasValue)
        {
            await LoadStatisticsAsync(filtered, statistics, cancellationToken);
            filtered = filtered.Where(item => RowOf(item, statistics)?.DifficultyLevel == query.DifficultyLevel.Value).ToList();
        }

        var page = filtered
            .OrderBy(item => item.Exam.CourseCode, StringComparer.Ordinal)
            .ThenByDescending(item => item.Exam.AcademicYear, StringComparer.Ordinal)
            .ThenByDescending(item => item.Exam.Season)
            .ThenBy(item => item.Exam.ExamType)
            .ThenBy(item => item.Exam.ExamId)
            .ThenBy(item => item.Question.CanonicalQuestionNumber)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();
        var history = entries
            .Where(item => item.TextKey.Length > 0)
            .ToLookup(item => (item.Exam.CatalogCourseId, item.TextKey));
        var needed = page.Concat(page.Where(item => item.TextKey.Length > 0).SelectMany(item => history[(item.Exam.CatalogCourseId, item.TextKey)])).ToList();
        await LoadStatisticsAsync(needed, statistics, cancellationToken);
        var items = page
            .Select(item => ToItem(item, item.TextKey.Length > 0 ? history[(item.Exam.CatalogCourseId, item.TextKey)].ToList() : [], statistics))
            .ToList();
        return new QuestionBankResponse(items, filtered.Count, query.Page, query.PageSize, courses, OutcomeOptions(entries));
    }

    private async Task<List<BankExam>> LoadExamsAsync(List<Guid> catalogCourseIds, CancellationToken cancellationToken)
    {
        return await dbContext.Exams.AsNoTracking()
            .Where(item => item.Status == ExamStatus.Completed && catalogCourseIds.Contains(item.Course.CatalogCourseId))
            .Select(item => new BankExam(
                item.Id,
                item.CourseId,
                item.ExamType,
                item.ExamDate,
                item.Course.CatalogCourseId,
                item.Course.CatalogCourse.Code,
                item.Course.CatalogCourse.Name,
                item.Course.Term.AcademicYear.Name,
                item.Course.Term.Season))
            .ToListAsync(cancellationToken);
    }

    private async Task<List<BankEntry>> LoadEntriesAsync(IReadOnlyCollection<BankExam> exams, CancellationToken cancellationToken)
    {
        var examIds = exams.Select(item => item.ExamId).ToList();
        var keys = await dbContext.ExamAnswerKeys.AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Questions)
            .Include(item => item.Booklets)
            .ThenInclude(item => item.Questions)
            .ThenInclude(item => item.ExamQuestion)
            .Where(item => examIds.Contains(item.ExamId))
            .ToDictionaryAsync(item => item.ExamId, cancellationToken);
        var mappings = (await dbContext.BookletQuestionMappings.AsNoTracking().Where(item => examIds.Contains(item.ExamId)).ToListAsync(cancellationToken))
            .ToLookup(item => item.BookletId);
        var links = (await dbContext.QuestionLearningOutcomes.AsNoTracking()
                .Where(item => examIds.Contains(item.ExamId))
                .Select(item => new
                {
                    item.ExamQuestionId,
                    Outcome = new QuestionBankItemOutcome(item.LearningOutcomeId, item.LearningOutcome.Code, item.LearningOutcome.Description, item.LearningOutcome.SetVersion.VersionNo, item.SharePercent)
                })
                .ToListAsync(cancellationToken))
            .ToLookup(item => item.ExamQuestionId, item => item.Outcome);
        var papers = await LoadApprovedQuestionsAsync(examIds, cancellationToken);
        var entries = new List<BankEntry>();
        foreach (var exam in exams)
        {
            if (!keys.TryGetValue(exam.ExamId, out var key)) continue;
            var booklets = key.Booklets
                .SelectMany(booklet => booklet.Questions.Select(question => (
                    Number: BookletMappingResolver.ReferenceNumber(booklet, question, mappings),
                    booklet.BookletCode,
                    question.Status)))
                .ToLookup(item => item.Number);
            foreach (var question in key.Questions)
            {
                var versions = booklets[question.CanonicalQuestionNumber].ToList();
                var cancelled = versions.Where(item => item.Status == ExamQuestionStatus.Cancelled).Select(item => item.BookletCode).OrderBy(item => item, StringComparer.Ordinal).ToList();
                var isCancelled = versions.Count > 0 ? cancelled.Count == versions.Count : question.Status == ExamQuestionStatus.Cancelled;
                var approved = papers.GetValueOrDefault((exam.ExamId, question.CanonicalQuestionNumber));
                entries.Add(new BankEntry(
                    exam,
                    question,
                    approved?.Text,
                    QuestionTextNormalizer.Normalize(approved?.Text),
                    approved?.Options ?? [],
                    links[question.Id].OrderBy(item => item.VersionNo).ThenBy(item => item.Code, StringComparer.Ordinal).ToList(),
                    cancelled,
                    isCancelled));
            }
        }

        return entries;
    }

    private async Task<Dictionary<(Guid ExamId, int Number), ApprovedQuestion>> LoadApprovedQuestionsAsync(List<Guid> examIds, CancellationToken cancellationToken)
    {
        var approvals = await dbContext.QuestionPaperApprovals.AsNoTracking()
            .Where(item => examIds.Contains(item.QuestionPaperVersion.ExamId))
            .Select(item => new { item.QuestionPaperVersion.ExamId, item.ApprovedAt, item.QuestionsJson })
            .ToListAsync(cancellationToken);
        var questions = new Dictionary<(Guid, int), ApprovedQuestion>();
        foreach (var group in approvals.GroupBy(item => item.ExamId))
        {
            var latest = group.OrderByDescending(item => item.ApprovedAt).First();
            foreach (var question in JsonSerializer.Deserialize<List<ApprovedQuestion>>(latest.QuestionsJson, ContentOptions) ?? [])
            {
                questions[(group.Key, question.Number)] = question;
            }
        }

        return questions;
    }

    private async Task LoadStatisticsAsync(IReadOnlyCollection<BankEntry> entries, Dictionary<Guid, IReadOnlyDictionary<int, QuestionAnalysisResponse>> statistics, CancellationToken cancellationToken)
    {
        var analysis = new AnalysisService(dbContext, accessPolicy, policies);
        foreach (var examId in entries.Select(item => item.Exam.ExamId).Distinct())
        {
            if (statistics.ContainsKey(examId)) continue;
            var response = await analysis.BuildWithoutAccessCheckAsync(examId, cancellationToken);
            statistics[examId] = response.Questions.ToDictionary(item => item.QuestionNumber);
        }
    }

    private static List<BankEntry> Filter(IReadOnlyCollection<BankEntry> entries, QuestionBankQuery query)
    {
        var search = QuestionTextNormalizer.Normalize(query.Search);
        return entries
            .Where(item => search.Length == 0
                || item.TextKey.Contains(search, StringComparison.Ordinal)
                || item.Options.Any(option => QuestionTextNormalizer.Normalize(option.Text).Contains(search, StringComparison.Ordinal)))
            .Where(item => !query.OutcomeId.HasValue || item.Outcomes.Any(outcome => outcome.OutcomeId == query.OutcomeId.Value))
            .ToList();
    }

    private static List<QuestionBankOutcome> OutcomeOptions(IReadOnlyCollection<BankEntry> entries)
    {
        return entries
            .SelectMany(entry => entry.Outcomes.Select(outcome => (entry.Exam.CourseCode, Option: new QuestionBankOutcome(outcome.OutcomeId, entry.Exam.CatalogCourseId, outcome.Code, outcome.Description, outcome.VersionNo))))
            .Distinct()
            .OrderBy(item => item.CourseCode, StringComparer.Ordinal)
            .ThenBy(item => item.Option.VersionNo)
            .ThenBy(item => item.Option.Code, StringComparer.Ordinal)
            .Select(item => item.Option)
            .ToList();
    }

    private static QuestionAnalysisResponse? RowOf(BankEntry entry, IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, QuestionAnalysisResponse>> statistics)
    {
        return statistics[entry.Exam.ExamId].GetValueOrDefault(entry.Question.CanonicalQuestionNumber);
    }

    private static QuestionBankItem ToItem(BankEntry entry, IReadOnlyCollection<BankEntry> uses, IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, QuestionAnalysisResponse>> statistics)
    {
        var row = RowOf(entry, statistics);
        var history = uses.Count < 2
            ? []
            : uses
                .OrderBy(item => item.Exam.AcademicYear, StringComparer.Ordinal)
                .ThenBy(item => item.Exam.Season)
                .ThenBy(item => item.Exam.ExamType)
                .ThenBy(item => item.Question.CanonicalQuestionNumber)
                .Select(item => ToUsage(item, RowOf(item, statistics)))
                .ToList();
        return new QuestionBankItem(
            entry.Question.Id,
            entry.Exam.CatalogCourseId,
            entry.Exam.CourseCode,
            entry.Exam.CourseName,
            entry.Exam.CourseId,
            entry.Exam.ExamId,
            entry.Exam.AcademicYear,
            entry.Exam.Season,
            entry.Exam.TermName,
            entry.Exam.ExamType,
            entry.Exam.ExamDate,
            entry.Question.CanonicalQuestionNumber,
            entry.Text,
            entry.TextKey.Length > 0,
            entry.Options,
            entry.Question.Points,
            entry.Outcomes,
            row?.ParticipatingCount,
            row?.SuccessRate,
            row?.CorrectRate,
            row?.Difficulty,
            row?.DifficultyLevel,
            row?.Discrimination,
            row?.DiscriminationNote,
            entry.IsCancelled,
            entry.CancelledBooklets,
            history);
    }

    private static QuestionUsage ToUsage(BankEntry entry, QuestionAnalysisResponse? row)
    {
        return new QuestionUsage(
            entry.Question.Id,
            entry.Exam.CourseId,
            entry.Exam.ExamId,
            entry.Exam.TermName,
            entry.Exam.ExamType,
            entry.Exam.ExamDate,
            entry.Question.CanonicalQuestionNumber,
            row?.CorrectRate,
            row?.Difficulty,
            row?.DifficultyLevel,
            row?.Discrimination,
            entry.IsCancelled);
    }

    private sealed record BankExam(Guid ExamId, Guid CourseId, ExamType ExamType, DateOnly? ExamDate, Guid CatalogCourseId, string CourseCode, string CourseName, string AcademicYear, TermSeason Season)
    {
        public string TermName => $"{AcademicYear} {(Season == TermSeason.Fall ? "Güz" : "Bahar")}";
    }

    private sealed record BankEntry(
        BankExam Exam,
        ExamQuestion Question,
        string? Text,
        string TextKey,
        IReadOnlyList<ParsedPaperOption> Options,
        IReadOnlyList<QuestionBankItemOutcome> Outcomes,
        IReadOnlyList<string> CancelledBooklets,
        bool IsCancelled);
}
