// Öğrenci, ders öğrenme çıktısı ve örnek kâğıt raporlarını dersi okuyabilen kullanıcıya sunar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Analysis;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Application.TermComparison;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class CourseReportService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : ICourseReportService
{
    private const string MissingTermStudentMessage = "Öğrenci dönem raporunda yer almıyor.";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    private AnalysisService Analysis => new(dbContext, accessPolicy, policies);

    private CourseReportReader Reader => new(dbContext, Analysis, policies);

    public async Task<IReadOnlyList<ReportStudentOption>?> GetStudentsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var names = await ReadStudentNamesAsync(courseId, cancellationToken);
        return names
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new ReportStudentOption(item.Key, item.Value))
            .ToList();
    }

    public async Task<StudentReportResponse?> GetStudentAsync(Guid courseId, string studentNumber, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var number = (studentNumber ?? string.Empty).Trim();
        var names = await ReadStudentNamesAsync(courseId, cancellationToken);
        if (!names.TryGetValue(number, out var name)) return null;
        var reader = Reader;
        var course = await reader.ReadHeadingAsync(courseId, cancellationToken);
        var readings = await reader.ReadCompletedExamsAsync(courseId, cancellationToken);
        var exams = new List<StudentExamLine>();
        var measures = new List<ExamOutcomeMeasure>();
        foreach (var reading in readings)
        {
            var student = reading.Overview.Students.FirstOrDefault(item => item.StudentNumber.Trim() == number);
            if (student is null) continue;
            exams.Add(new StudentExamLine(
                reading.ExamId,
                reading.ExamType,
                ExamTypeCodes.GetDisplayName(reading.ExamType),
                reading.ExamDate,
                student.Status,
                student.Status == "Değerlendirildi" ? student.Score : null));
            measures.AddRange(OutcomeMeasures.From(reading.Detail(student.StudentId)?.LearningOutcomes ?? []));
        }

        var term = await new TermReportReader(dbContext, policies).ReadAsync(courseId, cancellationToken);
        var report = term?.Response;
        var row = report?.Students.FirstOrDefault(item => item.StudentNumber == number);
        var components = row is null
            ? []
            : (report!.Components ?? [])
                .Select(item => new StudentComponentLine(item.Component, ExamTypeCodes.GetDisplayName(item.Component), item.Weight, TermReportBuilder.ScoreOf(row, item.Component)))
                .ToList();
        var threshold = await reader.ReadOutcomeThresholdAsync(courseId, cancellationToken);
        var outcomes = await BuildStudentOutcomesAsync(reader, courseId, readings, measures, threshold, cancellationToken);
        return new StudentReportResponse(
            courseId,
            course.Code,
            course.Name,
            course.TermName,
            number,
            row?.StudentName ?? name,
            exams,
            row,
            components,
            term?.UnavailableReason ?? (row is null ? MissingTermStudentMessage : null),
            report?.IsFrozen ?? false,
            report?.FreezeNotice,
            threshold,
            outcomes);
    }

    public async Task<ReportFile?> ExportStudentAsync(Guid courseId, string studentNumber, ReportFormat format, bool anonymous, CancellationToken cancellationToken)
    {
        var report = await GetStudentAsync(courseId, studentNumber, cancellationToken);
        if (report is null) return null;
        var course = await ReportCourseReader.ReadAsync(dbContext, courseId, cancellationToken);
        var model = StudentReportDocumentBuilder.Build(new StudentDocumentInput(course, ReportCourseReader.Today(), report, anonymous));
        if (anonymous) model = ReportAnonymizer.Scrub(model, await Reader.ReadIdentitiesAsync([courseId], cancellationToken));
        return ToFile(model, format, course.CourseCode, "ogrenci-raporu", anonymous ? string.Empty : report.StudentNumber);
    }

    public async Task<CourseOutcomeReportResponse?> GetOutcomesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId, cancellationToken);
        var reader = Reader;
        var course = await reader.ReadHeadingAsync(courseId, cancellationToken);
        var readings = await reader.ReadCompletedExamsAsync(courseId, cancellationToken);
        return await reader.BuildOutcomesAsync(course, readings, cancellationToken);
    }

    public async Task<ReportFile?> ExportOutcomesAsync(Guid courseId, ReportFormat format, CancellationToken cancellationToken)
    {
        var report = await GetOutcomesAsync(courseId, cancellationToken);
        if (report is null) return null;
        var course = await ReportCourseReader.ReadAsync(dbContext, courseId, cancellationToken);
        var model = CourseOutcomeDocumentBuilder.Build(new CourseOutcomeDocumentInput(course, ReportCourseReader.Today(), report));
        return ToFile(model, format, course.CourseCode, "ogrenme-ciktisi-raporu");
    }

    public async Task<SamplePapersResponse?> GetSamplePapersAsync(Guid examId, int perGroup, CancellationToken cancellationToken)
    {
        SamplePaperSelector.EnsureValid(perGroup);
        var courseId = await dbContext.Exams.AsNoTracking()
            .Where(item => item.Id == examId)
            .Select(item => (Guid?)item.CourseId)
            .SingleOrDefaultAsync(cancellationToken);
        if (courseId is null || !await accessPolicy.CanReadCourseAsync(courseId.Value, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, courseId.Value, cancellationToken);
        var course = await Reader.ReadHeadingAsync(courseId.Value, cancellationToken);
        var reading = await Analysis.ReadWithoutAccessCheckAsync(examId, cancellationToken);
        return CourseReportReader.BuildSamplePapers(course, reading, perGroup);
    }

    public async Task<ReportFile?> ExportSamplePapersAsync(Guid examId, ReportFormat format, bool anonymous, int perGroup, CancellationToken cancellationToken)
    {
        var samples = await GetSamplePapersAsync(examId, perGroup, cancellationToken);
        if (samples is null) return null;
        var course = await ReportCourseReader.ReadAsync(dbContext, samples.CourseId, cancellationToken);
        var model = SamplePaperDocumentBuilder.Build(new SamplePaperDocumentInput(course, ReportCourseReader.Today(), samples, anonymous));
        if (anonymous) model = ReportAnonymizer.Scrub(model, await Reader.ReadIdentitiesAsync([samples.CourseId], cancellationToken));
        return ToFile(model, format, course.CourseCode, samples.ExamTypeName, "ornek-kagitlar");
    }

    public async Task<ReportFile?> ExportSampleOpticalFormsAsync(Guid examId, bool anonymous, int perGroup, CancellationToken cancellationToken)
    {
        var samples = await GetSamplePapersAsync(examId, perGroup, cancellationToken);
        if (samples is null) return null;
        var evaluationType = await dbContext.Exams.AsNoTracking()
            .Where(item => item.Id == examId)
            .Select(item => item.EvaluationType)
            .SingleAsync(cancellationToken);
        if (evaluationType == EvaluationType.OpenEnded)
        {
            throw new InvalidOperationException("Optik görünümlü örnek kâğıt yalnızca çoktan seçmeli ve karma sınavlarda kullanılabilir.");
        }

        var course = await ReportCourseReader.ReadAsync(dbContext, samples.CourseId, cancellationToken);
        var forms = SamplePaperOpticalFormBuilder.Build(samples, course, anonymous, evaluationType == EvaluationType.Mixed);
        if (forms.Count == 0) throw new InvalidOperationException(samples.Message ?? "Örnek kâğıt için soru bazlı veri bulunamadı.");
        return new ReportFile(
            OpticalFormRenderer.Render(forms),
            ReportFormats.ContentType(ReportFormat.Pdf),
            ReportFormats.FileName(ReportFormat.Pdf, course.CourseCode, samples.ExamTypeName, "ornek-kagitlar-optik"));
    }

    private static ReportFile ToFile(ReportModel model, ReportFormat format, params string[] nameParts)
    {
        return new ReportFile(ReportRenderer.Render(model, format), ReportFormats.ContentType(format), ReportFormats.FileName(format, nameParts));
    }

    private async Task<Dictionary<string, string>> ReadStudentNamesAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var exams = await dbContext.Exams.AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .Select(item => new { item.Id, item.CreatedAt })
            .ToListAsync(cancellationToken);
        var examIds = exams.Select(item => item.Id).ToList();
        var students = await dbContext.ImportedStudents.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamImport.ExamId))
            .Select(item => new { item.ExamImport.ExamId, item.StudentNumber, item.FirstName, item.LastName })
            .ToListAsync(cancellationToken);
        var byExam = students.ToLookup(item => item.ExamId);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var exam in exams.OrderByDescending(item => item.CreatedAt))
        {
            foreach (var student in byExam[exam.Id]) names.TryAdd(student.StudentNumber.Trim(), $"{student.FirstName} {student.LastName}".Trim());
        }
        var frozen = await dbContext.TermResults.AsNoTracking().Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        foreach (var row in frozen) names.TryAdd(row.StudentNumber, row.StudentName);
        return names;
    }

    private static async Task<List<StudentOutcomeLine>> BuildStudentOutcomesAsync(
        CourseReportReader reader,
        Guid courseId,
        IReadOnlyList<ExamReading> readings,
        IReadOnlyCollection<ExamOutcomeMeasure> measures,
        decimal threshold,
        CancellationToken cancellationToken)
    {
        var definitions = await reader.ReadDefinitionsAsync(courseId, readings, cancellationToken);
        var combined = TermComparisonCalculator.CombineOutcomes(measures).ToDictionary(item => item.OutcomeId);
        var linkCounts = readings
            .SelectMany(item => item.Overview.LearningOutcomes)
            .GroupBy(item => item.Id)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Shares.Count));
        return definitions
            .Select(definition =>
            {
                var value = combined.GetValueOrDefault(definition.OutcomeId);
                return new StudentOutcomeLine(
                    definition.OutcomeId,
                    definition.Code,
                    definition.VersionNo,
                    definition.Description,
                    value?.SuccessRate,
                    value?.EarnedPoints ?? 0,
                    value?.DistributedPoints ?? 0,
                    OutcomeBreakdownCalculator.Status(linkCounts.GetValueOrDefault(definition.OutcomeId), value?.SuccessRate, threshold));
            })
            .ToList();
    }
}
