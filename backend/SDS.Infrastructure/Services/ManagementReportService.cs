// Bölüm ve fakülte dönem raporlarını dönem raporu hesabından, öğrenci kimliği içermeden sunar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class ManagementReportService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : IManagementReportService
{
    private const string CompleteStatus = "Tamamlandı";

    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<DepartmentReportResponse?> GetDepartmentAsync(Guid departmentId, Guid termId, CancellationToken cancellationToken)
    {
        var department = await dbContext.Departments.AsNoTracking()
            .Include(item => item.Faculty)
            .SingleOrDefaultAsync(item => item.Id == departmentId, cancellationToken);
        if (department is null) return null;
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        if (!scope.HeadDepartmentIds.Contains(departmentId) && !scope.DeanFacultyIds.Contains(department.FacultyId)) return null;
        var term = await LoadTermAsync(termId, cancellationToken);
        if (term is null) return null;
        var courses = await ReadCoursesAsync(departmentId, term, cancellationToken);
        return new DepartmentReportResponse(
            department.Id,
            department.Name,
            department.Faculty.Name,
            term.Id,
            TermName(term),
            term.Status,
            courses.Select(item => item.Line).ToList(),
            ManagementReportCalculator.Totals(courses));
    }

    public async Task<ReportFile?> ExportDepartmentAsync(Guid departmentId, Guid termId, ReportFormat format, CancellationToken cancellationToken)
    {
        var report = await GetDepartmentAsync(departmentId, termId, cancellationToken);
        if (report is null) return null;
        var model = ManagementReportDocumentBuilder.BuildDepartment(report, ReportCourseReader.Today());
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, report.DepartmentName, report.TermName, "bolum-raporu"));
    }

    public async Task<FacultyReportResponse?> GetFacultyAsync(Guid facultyId, Guid termId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageFacultyAsync(facultyId, cancellationToken)) return null;
        var faculty = await dbContext.Faculties.AsNoTracking().SingleOrDefaultAsync(item => item.Id == facultyId, cancellationToken);
        var term = await LoadTermAsync(termId, cancellationToken);
        if (faculty is null || term is null) return null;
        var departments = await dbContext.Departments.AsNoTracking().Where(item => item.FacultyId == facultyId).ToListAsync(cancellationToken);
        var lines = new List<DepartmentSummaryLine>();
        var all = new List<CourseSummarySource>();
        foreach (var department in departments.OrderBy(item => item.Name, StringComparer.CurrentCulture))
        {
            var courses = await ReadCoursesAsync(department.Id, term, cancellationToken);
            all.AddRange(courses);
            lines.Add(new DepartmentSummaryLine(department.Id, department.Name, ManagementReportCalculator.Totals(courses)));
        }
        return new FacultyReportResponse(faculty.Id, faculty.Name, term.Id, TermName(term), term.Status, lines, ManagementReportCalculator.Totals(all));
    }

    public async Task<ReportFile?> ExportFacultyAsync(Guid facultyId, Guid termId, ReportFormat format, CancellationToken cancellationToken)
    {
        var report = await GetFacultyAsync(facultyId, termId, cancellationToken);
        if (report is null) return null;
        var model = ManagementReportDocumentBuilder.BuildFaculty(report, ReportCourseReader.Today());
        return new ReportFile(
            ReportRenderer.Render(model, format),
            ReportFormats.ContentType(format),
            ReportFormats.FileName(format, report.FacultyName, report.TermName, "fakulte-raporu"));
    }

    private Task<Term?> LoadTermAsync(Guid termId, CancellationToken cancellationToken)
    {
        return dbContext.Terms.AsNoTracking()
            .Include(item => item.AcademicYear)
            .SingleOrDefaultAsync(item => item.Id == termId, cancellationToken);
    }

    private async Task<List<CourseSummarySource>> ReadCoursesAsync(Guid departmentId, Term term, CancellationToken cancellationToken)
    {
        var courses = await dbContext.Courses.AsNoTracking()
            .Where(item => item.DepartmentId == departmentId && item.TermId == term.Id)
            .Select(item => new { item.Id, item.Code, item.Name })
            .ToListAsync(cancellationToken);
        var sources = new List<CourseSummarySource>();
        foreach (var course in courses.OrderBy(item => item.Code, StringComparer.Ordinal))
        {
            var reading = await new TermReportReader(dbContext, policies).ReadAsync(course.Id, cancellationToken)
                ?? throw new InvalidOperationException("Dönem verisi okunurken ders bulunamadı.");
            var report = reading.Response;
            var summary = report?.Summary;
            var incomplete = await ReadIncompleteComponentsAsync(course.Id, term.Status, cancellationToken);
            var isComplete = incomplete.Count == 0 && report is not null;
            var status = isComplete
                ? CompleteStatus
                : $"Eksik: {string.Join(", ", incomplete.Select(ExamTypeCodes.GetDisplayName))}";
            var line = new CourseSummaryLine(
                course.Id,
                course.Code,
                course.Name,
                summary?.TotalStudents ?? await CountStudentsAsync(course.Id, cancellationToken),
                summary?.ParticipatingStudents,
                summary?.WeightedAverage,
                summary?.PassedCount,
                summary?.SuccessRate,
                isComplete,
                status,
                report?.IsFrozen ?? false,
                reading.UnavailableReason ?? (term.Status == TermStatus.Open ? null : report?.FreezeNotice));
            var scores = report?.Students.Where(item => item.WeightedScore.HasValue).Select(item => item.WeightedScore!.Value).ToList() ?? [];
            sources.Add(new CourseSummarySource(line, scores));
        }
        return sources;
    }

    private async Task<IReadOnlyList<ExamType>> ReadIncompleteComponentsAsync(Guid courseId, TermStatus status, CancellationToken cancellationToken)
    {
        if (status != TermStatus.Open)
        {
            var freeze = await dbContext.CourseTermFreezes.AsNoTracking().SingleOrDefaultAsync(item => item.CourseId == courseId, cancellationToken);
            if (freeze is not null)
            {
                return (freeze.IncompleteComponents ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(Enum.Parse<ExamType>)
                    .ToList();
            }
        }
        var inspection = await new TermReportBuilder(dbContext, policies).InspectAsync(courseId, cancellationToken);
        return inspection?.IncompleteComponents ?? [];
    }

    private async Task<int> CountStudentsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var examIds = await dbContext.Exams.AsNoTracking().Where(item => item.CourseId == courseId).Select(item => item.Id).ToListAsync(cancellationToken);
        var numbers = await dbContext.ImportedStudents.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamImport.ExamId))
            .Select(item => item.StudentNumber)
            .ToListAsync(cancellationToken);
        return numbers.Select(item => item.Trim()).Distinct(StringComparer.Ordinal).Count();
    }

    private static string TermName(Term term)
    {
        return $"{term.AcademicYear.Name} {(term.Season == TermSeason.Fall ? "Güz" : "Bahar")}";
    }
}
