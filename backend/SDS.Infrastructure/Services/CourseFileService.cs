// Ders değerlendirme metinlerini kaydeder ve dönemlik dersin MÜDEK değerlendirme dosyasını üretir.
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class CourseFileService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : ICourseFileService
{
    private const string LockedMessage = "Kapalı ya da arşivlenmiş dönemde ders değerlendirme metinleri değiştirilemez.";
    private const string NoCompletedExamMessage = "Tamamlanmış sınavı olmayan ders için ders değerlendirme dosyası oluşturulamaz.";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    private AnalysisService Analysis => new(dbContext, accessPolicy, policies);

    private CourseReportReader Reader => new(dbContext, Analysis, policies);

    public async Task<CourseEvaluationResponse?> GetEvaluationAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        return await BuildEvaluationAsync(courseId, cancellationToken);
    }

    public async Task<CourseEvaluationResponse?> SaveEvaluationAsync(Guid courseId, SaveCourseEvaluationRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanEditCourseAsync(courseId, cancellationToken)) return null;
        var course = await Reader.ReadHeadingAsync(courseId, cancellationToken);
        if (course.TermStatus != TermStatus.Open) throw new InvalidOperationException(LockedMessage);
        await TermWriteGuard.EnsureReportEditableAsync(dbContext, courseId, cancellationToken);
        var evaluation = Normalize(request.Evaluation, "Ders değerlendirmesi");
        var measures = Normalize(request.Measures, "Alınan önlemler");
        var record = await dbContext.CourseEvaluations.SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        if (record?.Evaluation != evaluation || record?.Measures != measures)
        {
            var previous = record is null ? null : Describe(record.Evaluation, record.Measures);
            if (record is null)
            {
                record = new CourseEvaluation { Id = Guid.NewGuid(), CourseId = courseId };
                dbContext.CourseEvaluations.Add(record);
            }
            record.Evaluation = evaluation;
            record.Measures = measures;
            record.UpdatedAt = DateTime.UtcNow;
            await auditLog.WriteAsync(AuditActions.CourseEvaluationSaved, "Course", courseId, previous, Describe(evaluation, measures), null, cancellationToken, new AuditContext(CourseId: courseId));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        return await BuildEvaluationAsync(courseId, cancellationToken);
    }

    public async Task<ReportFile?> ExportAsync(Guid courseId, ReportFormat format, bool anonymous, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var reader = Reader;
        var heading = await reader.ReadHeadingAsync(courseId, cancellationToken);
        var readings = await reader.ReadCompletedExamsAsync(courseId, cancellationToken);
        if (readings.Count == 0) throw new InvalidOperationException(NoCompletedExamMessage);
        var exams = readings
            .Select(reading => new CourseFileExam(
                ExamTypeCodes.GetDisplayName(reading.ExamType),
                reading.ExamDate,
                reading.Overview.Summary.ParticipatingStudents,
                reading.Overview.Summary.Average,
                reading.Overview.Summary.SuccessRate,
                reading.EvaluationNote,
                CourseReportReader.BuildSamplePapers(heading, reading)))
            .ToList();
        var outcomes = await reader.BuildOutcomesAsync(heading, readings, cancellationToken);
        var evaluation = await BuildEvaluationAsync(courseId, cancellationToken);
        var course = await ReportCourseReader.ReadAsync(dbContext, courseId, cancellationToken);
        var model = CourseFileDocumentBuilder.Build(new CourseFileDocumentInput(course, ReportCourseReader.Today(), exams, outcomes, evaluation, anonymous));
        if (anonymous) model = ReportAnonymizer.Scrub(model, await ReadCatalogIdentitiesAsync(courseId, cancellationToken));
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, course.CourseCode, "ders-degerlendirme-dosyasi"));
    }

    private async Task<CourseEvaluationResponse> BuildEvaluationAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var heading = await Reader.ReadHeadingAsync(courseId, cancellationToken);
        var record = await dbContext.CourseEvaluations.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
        var isLocked = heading.TermStatus != TermStatus.Open;
        var canEdit = !isLocked && !await TermWriteGuard.IsReportLockedAsync(dbContext, courseId, cancellationToken) && await accessPolicy.CanEditCourseAsync(courseId, cancellationToken);
        return new CourseEvaluationResponse(
            courseId,
            heading.TermName,
            record?.Evaluation,
            record?.Measures,
            isLocked,
            canEdit,
            await ReadPreviousAsync(courseId, cancellationToken));
    }

    private async Task<PreviousTermEvaluation?> ReadPreviousAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var catalogCourseId = await ReadCatalogCourseIdAsync(courseId, cancellationToken);
        var comparison = await new TermComparisonService(dbContext, accessPolicy, policies).GetAsync(catalogCourseId, cancellationToken);
        if (comparison is null) return null;
        var rows = comparison.Terms.ToList();
        var index = rows.FindIndex(item => item.CourseId == courseId);
        if (index < 0) return null;
        var current = rows[index];
        var previous = rows.Take(index).LastOrDefault(item => item.TermId != current.TermId);
        if (previous is null) return null;
        var before = previous.Outcomes.ToDictionary(item => item.OutcomeId, item => item.SuccessRate);
        var now = current.Outcomes.ToDictionary(item => item.OutcomeId, item => item.SuccessRate);
        var outcomes = comparison.Outcomes
            .Where(item => before.ContainsKey(item.OutcomeId) || now.ContainsKey(item.OutcomeId))
            .Select(item => new OutcomeTermComparisonLine(
                item.OutcomeId,
                item.Code,
                item.VersionNo,
                item.Description,
                before.GetValueOrDefault(item.OutcomeId),
                now.GetValueOrDefault(item.OutcomeId)))
            .ToList();
        var measures = await dbContext.CourseEvaluations.AsNoTracking()
            .Where(item => item.CourseId == previous.CourseId)
            .Select(item => item.Measures)
            .SingleOrDefaultAsync(cancellationToken);
        return new PreviousTermEvaluation(previous.CourseId, previous.TermName, measures, outcomes);
    }

    private Task<Guid> ReadCatalogCourseIdAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.CatalogCourseId).SingleAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<StudentIdentity>> ReadCatalogIdentitiesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var catalogCourseId = await ReadCatalogCourseIdAsync(courseId, cancellationToken);
        var courseIds = await dbContext.Courses.AsNoTracking()
            .Where(item => item.CatalogCourseId == catalogCourseId)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        return await Reader.ReadIdentitiesAsync(courseIds, cancellationToken);
    }

    private static string? Normalize(string? value, string fieldName)
    {
        var text = value is null ? string.Empty : ReportCells.Clean(value).Trim();
        if (text.Length > SaveCourseEvaluationRequest.MaximumTextLength) throw new ArgumentException($"{fieldName} en fazla {SaveCourseEvaluationRequest.MaximumTextLength} karakter olabilir.");
        return text.Length == 0 ? null : text;
    }

    private static string Describe(string? evaluation, string? measures)
    {
        return $"Değerlendirme={evaluation ?? "-"};Önlemler={measures ?? "-"}";
    }
}
