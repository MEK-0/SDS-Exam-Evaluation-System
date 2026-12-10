// Bölüm başkanı ve dekan için bölümdeki derslerin dönem değerlendirmesini listeler, PDF ve ZIP olarak indirir ve indirmeyi denetim kaydına yazar.
using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Reports;
using SDS.Application.ReportSubmissions;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class DepartmentEvaluationService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    IAuditLog auditLog,
    IGradingPolicyReader? policyReader = null) : IDepartmentEvaluationService
{
    private const string MissingFileName = "eksikler.txt";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<DepartmentEvaluationResponse?> GetAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken)
    {
        var department = await LoadDepartmentAsync(departmentId, cancellationToken);
        if (department is null) return null;
        await EnsureScopeAsync(department, cancellationToken);
        var report = await new ManagementReportService(dbContext, accessPolicy, policies).GetDepartmentAsync(departmentId, termId, false, cancellationToken);
        if (report is null) return null;
        var courseIds = report.Courses.Select(item => item.CourseId).ToList();
        var instructors = await ReadInstructorsAsync(courseIds, cancellationToken);
        var completed = await ReadCompletedExamCountsAsync(courseIds, cancellationToken);
        var submissions = await dbContext.CourseReportSubmissions.AsNoTracking().Where(item => courseIds.Contains(item.CourseId)).ToDictionaryAsync(item => item.CourseId, cancellationToken);
        var canReview = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).HeadDepartmentIds.Contains(departmentId);
        var lines = report.Courses
            .Select(item => new CourseEvaluationLine(
                item.CourseId,
                item.CourseCode,
                item.CourseName,
                instructors.GetValueOrDefault(item.CourseId) ?? [],
                completed.GetValueOrDefault(item.CourseId),
                item.IsComplete,
                item.IsFrozen,
                item.IsComplete ? item.Average : null,
                item.IsComplete ? item.PassRate : null,
                item.CompletionStatus,
                submissions.TryGetValue(item.CourseId, out var submission) ? submission.Status : ReportSubmissionStatus.Draft,
                submission?.SubmittedAt,
                canReview))
            .ToList();
        return new DepartmentEvaluationResponse(department.Id, department.Name, report.TermId, report.TermName, lines);
    }

    public async Task<ReportFile?> ExportCoursePdfAsync(Guid departmentId, Guid termId, Guid courseId, CancellationToken cancellationToken)
    {
        var report = await GetAsync(departmentId, termId, cancellationToken);
        var line = report?.Courses.SingleOrDefault(item => item.CourseId == courseId);
        if (report is null || line is null) return null;
        if (!line.TermEvaluationAvailable) throw new InvalidOperationException("Dersin dönem değerlendirmesi henüz hazır değil.");
        if (!IsSubmitted(line)) throw new UnauthorizedAccessException(ReportSubmissionMessages.NotSubmitted);
        var file = await RenderCoursePdfAsync(courseId, cancellationToken);
        if (file is null) return null;
        var facultyId = await FacultyIdAsync(departmentId, cancellationToken);
        await auditLog.WriteAsync(
            AuditActions.CourseTermEvaluationExported,
            AuditTargetTypes.Course,
            courseId,
            null,
            $"{line.CourseCode}; {report.TermName}",
            null,
            cancellationToken,
            new AuditContext(CourseId: courseId, FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return new ReportFile(file.Content, file.ContentType, EntryName(line.CourseCode));
    }

    public async Task<ReportFile?> ExportZipAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken)
    {
        var report = await GetAsync(departmentId, termId, cancellationToken);
        if (report is null) return null;
        if (report.Courses.Count == 0) throw new InvalidOperationException("Bölümde bu dönem için ders bulunamadı.");
        var ready = report.Courses.Where(item => item.TermEvaluationAvailable && IsSubmitted(item)).ToList();
        var missing = report.Courses.Where(item => !(item.TermEvaluationAvailable && IsSubmitted(item))).ToList();
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var line in ready)
            {
                var file = await RenderCoursePdfAsync(line.CourseId, cancellationToken);
                if (file is null) continue;
                await WriteEntryAsync(archive, EntryName(line.CourseCode), file.Content, cancellationToken);
            }
            if (missing.Count > 0)
            {
                var text = string.Join("\n", missing.Select(item => $"{item.CourseCode} - {item.CourseName}: {MissingReason(item)}")) + "\n";
                await WriteEntryAsync(archive, MissingFileName, new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray(), cancellationToken);
            }
        }
        var facultyId = await FacultyIdAsync(departmentId, cancellationToken);
        await auditLog.WriteAsync(
            AuditActions.DepartmentEvaluationExported,
            AuditTargetTypes.Department,
            departmentId,
            null,
            $"{report.DepartmentName}; {report.TermName}; Hazır={ready.Count}; Eksik={missing.Count}",
            null,
            cancellationToken,
            new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        var name = $"{Sanitize(report.DepartmentName)}-donem-degerlendirmeleri.zip";
        return new ReportFile(stream.ToArray(), "application/zip", name);
    }

    private static bool IsSubmitted(CourseEvaluationLine line)
    {
        return line.ReportStatus is ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted;
    }

    private static string MissingReason(CourseEvaluationLine line)
    {
        if (!line.TermEvaluationAvailable) return line.Status;
        var state = line.ReportStatus == ReportSubmissionStatus.RevisionRequested ? "Revizyon istendi" : "Taslak";
        return $"Rapor bölüm başkanlığına gönderilmedi ({state})";
    }

    private Task<ReportFile?> RenderCoursePdfAsync(Guid courseId, CancellationToken cancellationToken)
    {
        return new TermAnalysisService(dbContext, accessPolicy, policies).ExportAsync(courseId, ReportFormat.Pdf, cancellationToken);
    }

    private static async Task WriteEntryAsync(ZipArchive archive, string name, byte[] content, CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        await using var target = entry.Open();
        await target.WriteAsync(content, cancellationToken);
    }

    private static string EntryName(string courseCode)
    {
        return $"{Sanitize(courseCode)}-donem-degerlendirmesi.pdf";
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Trim().Select(item => invalid.Contains(item) || item == ' ' ? '-' : item).ToArray());
        return cleaned.Length == 0 ? "ders" : cleaned;
    }

    private async Task<Department?> LoadDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        return await dbContext.Departments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == departmentId, cancellationToken);
    }

    private async Task EnsureScopeAsync(Department department, CancellationToken cancellationToken)
    {
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var allowed = scope.HeadDepartmentIds.Contains(department.Id) || scope.DeanFacultyIds.Contains(department.FacultyId);
        if (!allowed) throw new UnauthorizedAccessException("Bu bölümün dönem değerlendirmesini görüntüleme yetkiniz yok.");
    }

    private async Task<Guid?> FacultyIdAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        return await dbContext.Departments.AsNoTracking().Where(item => item.Id == departmentId).Select(item => (Guid?)item.FacultyId).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> ReadInstructorsAsync(List<Guid> courseIds, CancellationToken cancellationToken)
    {
        var rows = await dbContext.CourseStaff.AsNoTracking()
            .Where(item => courseIds.Contains(item.CourseId) && item.Kind == CourseStaffKind.Responsible)
            .Select(item => new { item.CourseId, item.User.DisplayName })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(item => item.CourseId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(item => item.DisplayName).OrderBy(name => name, StringComparer.CurrentCulture).ToList());
    }

    private async Task<Dictionary<Guid, int>> ReadCompletedExamCountsAsync(List<Guid> courseIds, CancellationToken cancellationToken)
    {
        var rows = await dbContext.Exams.AsNoTracking()
            .Where(item => courseIds.Contains(item.CourseId) && item.Status == ExamStatus.Completed)
            .GroupBy(item => item.CourseId)
            .Select(group => new { CourseId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(item => item.CourseId, item => item.Count);
    }
}
