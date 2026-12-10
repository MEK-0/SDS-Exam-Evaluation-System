// Ders ve akademik yıl işlemlerini veritabanı üzerinden yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;

namespace SDS.Infrastructure.Services;

public sealed partial class CourseService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog) : ICourseService
{
    public async Task<IReadOnlyCollection<AcademicYearResponse>> GetAcademicYearsAsync(CancellationToken cancellationToken) => await dbContext.AcademicYears.AsNoTracking().OrderByDescending(item => item.Name).Select(item => new AcademicYearResponse(item.Id, item.Name, item.IsActive)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyCollection<CourseResponse>> GetCoursesAsync(CancellationToken cancellationToken)
    {
        var readableCourseIds = await accessPolicy.GetReadableCourseIdsAsync(cancellationToken) ?? [];
        var query = dbContext.Courses.AsNoTracking().Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).Where(item => readableCourseIds.Contains(item.Id));
        var courses = await query.OrderBy(item => item.Code).ToListAsync(cancellationToken);
        var evaluable = await GetEvaluableCourseIdsAsync(courses, cancellationToken);
        var permissions = await accessPolicy.GetCoursePermissionsAsync(courses.Select(item => item.Id).ToList(), cancellationToken);
        var submissions = await GetSubmissionsAsync(courses.Select(item => item.Id).ToList(), cancellationToken);
        return courses.Select(item => WithReport(WithPermissions(InfrastructureServiceSupport.ToResponse(item, evaluable.Contains(item.Id)), permissions), item, submissions)).ToList();
    }

    public async Task<CourseResponse?> GetCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var course = await dbContext.Courses.AsNoTracking().Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        return await ToResponseAsync(course, cancellationToken);
    }

    public async Task<CourseResponse> CreateCourseAsync(CreateCourseRequest request, CancellationToken cancellationToken)
    {
        var catalogCourse = await dbContext.CatalogCourses
            .Include(item => item.Department)
            .SingleOrDefaultAsync(item => item.Id == request.CatalogCourseId, cancellationToken)
            ?? throw new ArgumentException("Katalog dersi bulunamadı.");
        if (!await accessPolicy.CanCreateCourseAsync(catalogCourse.DepartmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümde ders oluşturma yetkiniz yok.");
        if (!catalogCourse.IsActive) throw new InvalidOperationException("Katalogda pasif olan ders açılamaz.");
        var term = await RequireOpenTermAsync(request.TermId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var alreadyOpened = await dbContext.Courses.AnyAsync(
            item => item.TermId == term.Id
                && item.DepartmentId == catalogCourse.DepartmentId
                && (item.Code == catalogCourse.Code || item.CatalogCourseId == catalogCourse.Id),
            cancellationToken);
        if (alreadyOpened) throw new InvalidOperationException("Bu ders bu dönemde zaten açılmış.");
        var responsibleId = await ResolveResponsibleAsync(request.ResponsibleUserId, catalogCourse, cancellationToken);
        var course = await CourseOpener.AddAsync(dbContext, auditLog, catalogCourse, term, catalogCourse.Department.FacultyId, responsibleId, currentUser.Get().Id, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.AcademicYear).LoadAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.Department).LoadAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.Term).LoadAsync(cancellationToken);
        return await ToResponseAsync(course, cancellationToken);
    }

    public async Task<OpenTermCoursesResponse> OpenTermCoursesAsync(OpenTermCoursesRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanCreateCourseAsync(request.DepartmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümde ders oluşturma yetkiniz yok.");
        var facultyId = await dbContext.Departments
            .Where(item => item.Id == request.DepartmentId)
            .Select(item => item.FacultyId)
            .SingleAsync(cancellationToken);
        var term = await RequireOpenTermAsync(request.TermId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var response = await CourseOpener.OpenTermAsync(dbContext, auditLog, request.DepartmentId, facultyId, term, currentUser.Get().Id, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return response;
    }

    private Task<IReadOnlySet<Guid>> GetEvaluableCourseIdsAsync(IReadOnlyCollection<Course> courses, CancellationToken cancellationToken)
    {
        return new AssessmentPlanReader(dbContext, new GradingPolicyReader(dbContext)).GetEvaluableCourseIdsAsync(courses, cancellationToken);
    }

    private async Task<CourseResponse> ToResponseAsync(Course course, CancellationToken cancellationToken)
    {
        var evaluable = await GetEvaluableCourseIdsAsync([course], cancellationToken);
        var permissions = await accessPolicy.GetCoursePermissionsAsync([course.Id], cancellationToken);

        var submissions = await GetSubmissionsAsync([course.Id], cancellationToken);
        return WithReport(WithPermissions(InfrastructureServiceSupport.ToResponse(course, evaluable.Contains(course.Id)), permissions), course, submissions);
    }

    private async Task<IReadOnlyDictionary<Guid, CourseReportSubmission>> GetSubmissionsAsync(IReadOnlyCollection<Guid> courseIds, CancellationToken cancellationToken)
    {
        var ids = courseIds.ToList();
        return await dbContext.CourseReportSubmissions.AsNoTracking()
            .Where(item => ids.Contains(item.CourseId))
            .ToDictionaryAsync(item => item.CourseId, cancellationToken);
    }

    private static CourseResponse WithReport(CourseResponse response, Course course, IReadOnlyDictionary<Guid, CourseReportSubmission> submissions)
    {
        submissions.TryGetValue(course.Id, out var submission);
        var status = submission?.Status ?? ReportSubmissionStatus.Draft;
        var locked = status is ReportSubmissionStatus.Submitted or ReportSubmissionStatus.Accepted;
        var open = course.Term.Status == TermStatus.Open;
        return response with
        {
            CanEdit = response.CanEdit && !locked,
            ReportLocked = response.CanEdit && locked,
            ReportStatus = status,
            ReportSubmittedAt = submission?.SubmittedAt,
            ReportRevisionNote = status == ReportSubmissionStatus.RevisionRequested ? submission?.RevisionNote : null,
            CanSubmitReport = open && response.CanManageStaff && status is ReportSubmissionStatus.Draft or ReportSubmissionStatus.RevisionRequested,
            CanWithdrawReport = open && response.CanManageStaff && status == ReportSubmissionStatus.Submitted
        };
    }


    private static CourseResponse WithPermissions(CourseResponse response, IReadOnlyDictionary<Guid, CoursePermissions> permissions)
    {
        var granted = permissions.TryGetValue(response.Id, out var found) ? found : CoursePermissions.None;
        return response with { CanEdit = granted.CanEdit, CanManageStaff = granted.CanManageStaff, CanManageResponsibles = granted.CanManageResponsibles };
    }

    private async Task<Term> RequireOpenTermAsync(Guid termId, CancellationToken cancellationToken)
    {
        var term = await dbContext.Terms
            .Include(item => item.AcademicYear)
            .SingleOrDefaultAsync(item => item.Id == termId, cancellationToken)
            ?? throw new ArgumentException("Dönem bulunamadı.");
        if (term.Status != TermStatus.Open) throw new InvalidOperationException("Yalnız açık dönemde ders açılabilir.");
        return term;
    }

    private async Task<Guid?> ResolveResponsibleAsync(Guid? requestedUserId, CatalogCourse catalogCourse, CancellationToken cancellationToken)
    {
        if (requestedUserId is null) return await CourseOpener.FindCoordinatorAsync(dbContext, catalogCourse, cancellationToken);
        var exists = await dbContext.Users.AnyAsync(item => item.Id == requestedUserId.Value && item.IsActive, cancellationToken);
        if (!exists) throw new ArgumentException("Sorumlu öğretim elemanı bulunamadı veya pasif.");
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, requestedUserId.Value, cancellationToken);
        return requestedUserId;
    }

    public async Task<CourseResponse?> UpdateCourseAsync(Guid courseId, UpdateCourseRequest request, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null || !await accessPolicy.CanCreateCourseAsync(course.DepartmentId, cancellationToken)) return null;
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        await EnsureCodeIsFreeAsync(course, request.AcademicYearId, normalizedCode, cancellationToken);
        if (course.AcademicYearId != request.AcademicYearId) await EnsureMovableAsync(course, request.AcademicYearId, cancellationToken);
        var previousCode = $"Code={course.Code}";
        if (course.Code != normalizedCode) await RelinkCatalogCourseAsync(course, normalizedCode, request.Name.Trim(), cancellationToken);
        course.Code = normalizedCode;
        course.Name = request.Name.Trim();
        if (course.AcademicYearId != request.AcademicYearId)
        {
            if (!await dbContext.AcademicYears.AnyAsync(item => item.Id == request.AcademicYearId, cancellationToken)) throw new ArgumentException("Akademik yıl bulunamadı.");
            var term = await InstitutionDefaults.EnsureFallTermAsync(dbContext, request.AcademicYearId, cancellationToken);
            course.AcademicYearId = request.AcademicYearId;
            course.TermId = term.Id;
            course.AcademicYear = await dbContext.AcademicYears.SingleAsync(item => item.Id == request.AcademicYearId, cancellationToken);
            course.Term = term;
        }
        course.UpdatedAt = DateTime.UtcNow;
        await auditLog.WriteAsync(AuditActions.CourseUpdated, "Course", course.Id, previousCode, $"Code={course.Code}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(course, cancellationToken);
    }

    private async Task EnsureMovableAsync(Course course, Guid academicYearId, CancellationToken cancellationToken)
    {
        if (course.Term.Status == TermStatus.Archived) throw new InvalidOperationException("Arşivlenmiş dönemdeki ders başka bir döneme veya akademik yıla taşınamaz.");
        if (course.Term.Status == TermStatus.Closed) throw new InvalidOperationException("Kapalı dönemdeki ders başka bir döneme veya akademik yıla taşınamaz.");
        var targetLocked = await dbContext.Terms.AnyAsync(
            item => item.AcademicYearId == academicYearId && item.Season == TermSeason.Fall && item.Status != TermStatus.Open,
            cancellationToken);
        if (targetLocked) throw new InvalidOperationException("Ders kapalı ya da arşivlenmiş bir döneme taşınamaz.");
    }

    private async Task EnsureCodeIsFreeAsync(Course course, Guid academicYearId, string code, CancellationToken cancellationToken)
    {
        var termId = course.AcademicYearId == academicYearId
            ? course.TermId
            : await dbContext.Terms
                .Where(item => item.AcademicYearId == academicYearId && item.Season == TermSeason.Fall)
                .Select(item => (Guid?)item.Id)
                .SingleOrDefaultAsync(cancellationToken);
        if (termId is null) return;
        var taken = await dbContext.Courses.AnyAsync(
            item => item.Id != course.Id && item.TermId == termId.Value && item.DepartmentId == course.DepartmentId && item.Code == code,
            cancellationToken);
        if (taken) throw new InvalidOperationException("Bu dönemde bölümde aynı ders kodu zaten kullanılıyor.");
    }

    private async Task RelinkCatalogCourseAsync(Course course, string code, string name, CancellationToken cancellationToken)
    {
        if (course.OutcomeSetVersionId.HasValue) throw new InvalidOperationException("Öğrenme çıktısı bağlı dersin kodu değiştirilemez.");
        var catalogCourse = await CatalogLinker.EnsureCatalogCourseAsync(dbContext, course.DepartmentId, code, name, cancellationToken);
        var currentVersion = await CatalogLinker.GetCurrentVersionAsync(dbContext, catalogCourse.Id, cancellationToken);
        course.CatalogCourseId = catalogCourse.Id;
        course.OutcomeSetVersionId = currentVersion?.Id;
    }

    public async Task<IReadOnlyCollection<CourseStaffResponse>?> GetStaffAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        return await dbContext.CourseStaff
            .AsNoTracking()
            .Where(item => item.CourseId == courseId)
            .OrderBy(item => item.Kind)
            .ThenBy(item => item.User.DisplayName)
            .Select(item => new CourseStaffResponse(item.UserId, item.User.DisplayName, item.User.Username, item.Kind, item.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<AssistantCandidateResponse>?> SearchAssistantCandidatesAsync(Guid courseId, string? search, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) return null;
        var term = (search ?? string.Empty).Trim().ToLowerInvariant();
        if (term.Length < 3) return [];
        return await dbContext.Users
            .AsNoTracking()
            .Where(item => item.IsActive)
            .Where(item => item.DisplayName.ToLower().Contains(term) || item.Username.ToLower().Contains(term))
            .Where(item => !dbContext.CourseStaff.Any(staff => staff.CourseId == courseId && staff.UserId == item.Id))
            .OrderBy(item => item.DisplayName)
            .ThenBy(item => item.Username)
            .Take(10)
            .Select(item => new AssistantCandidateResponse(item.Id, item.DisplayName, item.Username, item.Department == null ? null : item.Department.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AddAssistantAsync(Guid courseId, AddAssistantRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) return false;
        if (!await dbContext.Users.AnyAsync(item => item.Id == request.UserId && item.IsActive, cancellationToken)) return false;
        if (await dbContext.CourseStaff.AnyAsync(item => item.CourseId == courseId && item.UserId == request.UserId, cancellationToken)) throw new InvalidOperationException("Bu kullanıcı zaten dersin personeli.");
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, request.UserId, cancellationToken);
        dbContext.CourseStaff.Add(new CourseStaff { CourseId = courseId, UserId = request.UserId, Kind = CourseStaffKind.Assistant, AssignedByUserId = currentUser.Get().Id, CreatedAt = DateTime.UtcNow });
        await auditLog.WriteAsync(AuditActions.AssistantAssigned, "Course", courseId, null, $"UserId={request.UserId}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RemoveAssistantAsync(Guid courseId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseStaffAsync(courseId, cancellationToken)) return false;
        var row = await dbContext.CourseStaff.SingleOrDefaultAsync(item => item.CourseId == courseId && item.UserId == userId, cancellationToken);
        if (row is null) return false;
        if (row.Kind != CourseStaffKind.Assistant) throw new InvalidOperationException("Bu kullanıcı yardımcı değil; sorumlu öğretim elemanı bu uçtan kaldırılamaz.");
        dbContext.CourseStaff.Remove(row);
        await auditLog.WriteAsync(AuditActions.AssistantRemoved, "Course", courseId, $"UserId={userId}", null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> AssignInstructorAsync(Guid courseId, AssignInstructorRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken)) return false;
        if (!await dbContext.Courses.AnyAsync(item => item.Id == courseId, cancellationToken) || !await dbContext.Users.AnyAsync(item => item.Id == request.UserId, cancellationToken)) return false;
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, request.UserId, cancellationToken);
        if (!await dbContext.CourseStaff.AnyAsync(item => item.CourseId == courseId && item.UserId == request.UserId, cancellationToken))
        {
            dbContext.CourseStaff.Add(new CourseStaff { CourseId = courseId, UserId = request.UserId, Kind = CourseStaffKind.Responsible, AssignedByUserId = currentUser.Get().Id, CreatedAt = DateTime.UtcNow });
            await auditLog.WriteAsync(AuditActions.ResponsibleAssigned, "Course", courseId, null, $"UserId={request.UserId}", null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}
