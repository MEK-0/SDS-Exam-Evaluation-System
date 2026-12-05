// Aynı katalog dersinin dönemlik derslerini dönem raporu ve sınav analizi hesaplarıyla karşılaştırır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.GradingPolicies;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class TermComparisonService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : ITermComparisonService
{
    private const string SingleTermMessage = "Karşılaştırma için dersin en az iki dönemde açılmış olması gerekir.";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<TermComparisonResponse?> GetAsync(Guid catalogCourseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCatalogCourseAsync(catalogCourseId, cancellationToken)) return null;
        var catalog = await dbContext.CatalogCourses.AsNoTracking()
            .Include(item => item.Department)
            .SingleOrDefaultAsync(item => item.Id == catalogCourseId, cancellationToken);
        if (catalog is null) return null;
        var offerings = await dbContext.Courses.AsNoTracking()
            .Include(item => item.Term)
            .ThenInclude(item => item.AcademicYear)
            .Where(item => item.CatalogCourseId == catalogCourseId)
            .ToListAsync(cancellationToken);
        var rows = new List<TermComparisonRow>();
        var versionNumbers = new Dictionary<Guid, ComparisonOutcome>();
        foreach (var offering in offerings.OrderBy(item => item.Term.AcademicYear.Name, StringComparer.Ordinal).ThenBy(item => item.Term.Season).ThenBy(item => item.Code, StringComparer.Ordinal))
        {
            rows.Add(await BuildRowAsync(offering, versionNumbers, cancellationToken));
        }

        var outcomes = versionNumbers.Values
            .OrderBy(item => item.VersionNo)
            .ThenBy(item => item.DisplayOrder)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToList();
        var canCompare = rows.Select(item => item.TermId).Distinct().Count() > 1;
        return new TermComparisonResponse(
            catalog.Id,
            catalog.Code,
            catalog.Name,
            catalog.Department.Name,
            TermComparisonCalculator.MarkVersionChanges(rows),
            outcomes,
            outcomes.Select(item => item.VersionNo).Distinct().Count() > 1,
            TermComparisonCalculator.DefinitionChanges(outcomes),
            canCompare,
            canCompare ? null : SingleTermMessage);
    }

    public async Task<ReportFile?> ExportAsync(Guid catalogCourseId, ReportFormat format, CancellationToken cancellationToken)
    {
        var response = await GetAsync(catalogCourseId, cancellationToken);
        if (response is null) return null;
        var facultyName = await dbContext.CatalogCourses.AsNoTracking()
            .Where(item => item.Id == catalogCourseId)
            .Select(item => item.Department.Faculty.Name)
            .SingleAsync(cancellationToken);
        var model = TermComparisonDocumentBuilder.Build(new TermComparisonDocumentInput(facultyName, ReportCourseReader.Today(), response));
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, response.CourseCode, "donem-karsilastirma"));
    }

    private async Task<TermComparisonRow> BuildRowAsync(Course offering, Dictionary<Guid, ComparisonOutcome> definitions, CancellationToken cancellationToken)
    {
        var reading = await new TermReportReader(dbContext, policies).ReadAsync(offering.Id, cancellationToken)
            ?? throw new InvalidOperationException("Dönem verisi okunurken ders bulunamadı.");
        var examIds = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == offering.Id && item.Status == ExamStatus.Completed)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        var measures = await MeasureOutcomesAsync(examIds, cancellationToken);
        var outcomeIds = measures.Select(item => item.OutcomeId).Distinct().ToList();
        var used = await dbContext.LearningOutcomes.AsNoTracking()
            .Where(item => outcomeIds.Contains(item.Id))
            .Select(item => new ComparisonOutcome(item.Id, item.Code, item.SetVersion.VersionNo, item.Description, item.DisplayOrder))
            .ToListAsync(cancellationToken);
        foreach (var outcome in used) definitions[outcome.OutcomeId] = outcome;
        var report = reading.Response;
        var summary = report?.Summary;
        var isOpen = offering.Term.Status == TermStatus.Open;
        return new TermComparisonRow(
            offering.Id,
            offering.TermId,
            offering.Term.AcademicYear.Name,
            offering.Term.Season,
            $"{offering.Term.AcademicYear.Name} {(offering.Term.Season == TermSeason.Fall ? "Güz" : "Bahar")}",
            offering.Term.Status,
            examIds.Count > 0 || summary is { TotalStudents: > 0 },
            summary is { TotalStudents: > 0 } ? summary.ParticipatingStudents : null,
            summary?.WeightedAverage,
            summary?.SuccessRate,
            report?.IsFrozen ?? false,
            report?.MethodVersion,
            reading.UnavailableReason ?? (isOpen ? null : report?.FreezeNotice),
            used.Select(item => item.VersionNo).Distinct().OrderBy(item => item).ToList(),
            false,
            TermComparisonCalculator.CombineOutcomes(measures));
    }

    private async Task<List<ExamOutcomeMeasure>> MeasureOutcomesAsync(IReadOnlyCollection<Guid> examIds, CancellationToken cancellationToken)
    {
        var mappedExamIds = await dbContext.QuestionLearningOutcomes.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamId))
            .Select(item => item.ExamId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var analysis = new AnalysisService(dbContext, accessPolicy, policies);
        var measures = new List<ExamOutcomeMeasure>();
        foreach (var examId in mappedExamIds)
        {
            var response = await analysis.BuildWithoutAccessCheckAsync(examId, cancellationToken);
            measures.AddRange(response.LearningOutcomes.Select(outcome => new ExamOutcomeMeasure(
                outcome.Id,
                outcome.SuccessRate,
                (outcome.Contributions ?? [])
                    .Where(item => !item.IsExcluded && item.SuccessRate.HasValue)
                    .Sum(item => item.Points * item.SharePercent / 100m))));
        }

        return measures;
    }
}
