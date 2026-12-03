// Ders ve akademik yıl işlemlerini veritabanı üzerinden yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;

namespace SDS.Infrastructure.Services;

public sealed class CourseService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog) : ICourseService
{
    public async Task<IReadOnlyCollection<AcademicYearResponse>> GetAcademicYearsAsync(CancellationToken cancellationToken) => await dbContext.AcademicYears.AsNoTracking().OrderByDescending(item => item.Name).Select(item => new AcademicYearResponse(item.Id, item.Name, item.IsActive)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyCollection<CourseResponse>> GetCoursesAsync(CancellationToken cancellationToken)
    {
        var readableCourseIds = await accessPolicy.GetReadableCourseIdsAsync(cancellationToken) ?? [];
        var query = dbContext.Courses.AsNoTracking().Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).Where(item => readableCourseIds.Contains(item.Id));
        var courses = await query.OrderBy(item => item.Code).ToListAsync(cancellationToken);
        return courses.Select(InfrastructureServiceSupport.ToResponse).ToList();
    }

    public async Task<CourseResponse?> GetCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var course = await dbContext.Courses.AsNoTracking().Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        return InfrastructureServiceSupport.ToResponse(course);
    }

    public async Task<CourseResponse> CreateCourseAsync(CreateCourseRequest request, CancellationToken cancellationToken)
    {
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        if (!await dbContext.AcademicYears.AnyAsync(item => item.Id == request.AcademicYearId, cancellationToken)) throw new ArgumentException("Akademik yıl bulunamadı.");
        if (await dbContext.Courses.AnyAsync(item => item.AcademicYearId == request.AcademicYearId && item.Code == normalizedCode, cancellationToken)) throw new InvalidOperationException("Bu akademik yılda aynı ders kodu zaten kullanılıyor.");
        var department = request.DepartmentId.HasValue
            ? await dbContext.Departments.SingleOrDefaultAsync(item => item.Id == request.DepartmentId.Value, cancellationToken) ?? throw new ArgumentException("Bölüm bulunamadı.")
            : await InstitutionDefaults.EnsureDefaultDepartmentAsync(dbContext, cancellationToken);
        if (!await accessPolicy.CanCreateCourseAsync(department.Id, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümde ders oluşturma yetkiniz yok.");
        var term = await InstitutionDefaults.EnsureFallTermAsync(dbContext, request.AcademicYearId, cancellationToken);
        var catalogCourse = await CatalogLinker.EnsureCatalogCourseAsync(dbContext, department.Id, normalizedCode, request.Name.Trim(), cancellationToken);
        var currentVersion = await CatalogLinker.GetCurrentVersionAsync(dbContext, catalogCourse.Id, cancellationToken);
        var course = new Course { Id = Guid.NewGuid(), Code = normalizedCode, Name = request.Name.Trim(), AcademicYearId = request.AcademicYearId, DepartmentId = department.Id, TermId = term.Id, CatalogCourseId = catalogCourse.Id, OutcomeSetVersionId = currentVersion?.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        dbContext.Courses.Add(course);
        await auditLog.WriteAsync(AuditActions.CourseCreated, "Course", course.Id, null, $"Code={course.Code}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.AcademicYear).LoadAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.Department).LoadAsync(cancellationToken);
        await dbContext.Entry(course).Reference(item => item.Term).LoadAsync(cancellationToken);
        return InfrastructureServiceSupport.ToResponse(course);
    }

    public async Task<CourseResponse?> UpdateCourseAsync(Guid courseId, UpdateCourseRequest request, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.Include(item => item.AcademicYear).Include(item => item.Department).Include(item => item.Term).Include(item => item.Staff).Include(item => item.Exams).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null || !await accessPolicy.CanCreateCourseAsync(course.DepartmentId, cancellationToken)) return null;
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        if (await dbContext.Courses.AnyAsync(item => item.Id != courseId && item.AcademicYearId == request.AcademicYearId && item.Code == normalizedCode, cancellationToken)) throw new InvalidOperationException("Bu akademik yılda aynı ders kodu zaten kullanılıyor.");
        if (course.AcademicYearId != request.AcademicYearId && course.Term.Status == TermStatus.Archived)
        {
            throw new InvalidOperationException("Arşivlenmiş dönemdeki ders başka bir döneme veya akademik yıla taşınamaz.");
        }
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
        return InfrastructureServiceSupport.ToResponse(course);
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
        if (!await dbContext.CourseStaff.AnyAsync(item => item.CourseId == courseId && item.UserId == request.UserId, cancellationToken))
        {
            dbContext.CourseStaff.Add(new CourseStaff { CourseId = courseId, UserId = request.UserId, Kind = CourseStaffKind.Responsible, AssignedByUserId = currentUser.Get().Id, CreatedAt = DateTime.UtcNow });
            await auditLog.WriteAsync(AuditActions.ResponsibleAssigned, "Course", courseId, null, $"UserId={request.UserId}", null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}
