// Dekanlığın akademik yıl, dönem, bölüm ve yönetim rolü işlemlerini yürütür; okuma çağıranın kapsamıyla sınırlıdır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Organization;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class OrganizationService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog, TermResultFreezer? termResultFreezer = null) : IOrganizationService
{
    private readonly TermResultFreezer freezer = termResultFreezer ?? new TermResultFreezer(dbContext);

    public async Task<OrganizationResponse> GetOrganizationAsync(CancellationToken cancellationToken)
    {
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var headDepartments = scope.HeadDepartmentIds.ToList();
        var deanFaculties = scope.DeanFacultyIds.ToList();
        if (deanFaculties.Count == 0 && headDepartments.Count == 0) return new OrganizationResponse([]);
        var headFaculties = await dbContext.Departments
            .AsNoTracking()
            .Where(item => headDepartments.Contains(item.Id))
            .Select(item => item.FacultyId)
            .ToListAsync(cancellationToken);
        var facultyIds = deanFaculties.Concat(headFaculties).Distinct().ToList();
        var faculties = await dbContext.Faculties.AsNoTracking().Where(item => facultyIds.Contains(item.Id)).OrderBy(item => item.Name).ToListAsync(cancellationToken);
        var departments = await dbContext.Departments.AsNoTracking().Where(item => facultyIds.Contains(item.FacultyId)).OrderBy(item => item.Name).ToListAsync(cancellationToken);
        var departmentIds = departments.Select(item => item.Id).ToList();
        var assignments = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.Role == ManagementRole.Dean && item.FacultyId != null && facultyIds.Contains(item.FacultyId.Value)
                || item.Role == ManagementRole.DepartmentHead && item.DepartmentId != null && departmentIds.Contains(item.DepartmentId.Value))
            .Select(item => new { item.Role, item.FacultyId, item.DepartmentId, item.UserId, item.User.DisplayName })
            .ToListAsync(cancellationToken);
        var years = await LoadYearsAsync(cancellationToken);
        var nodes = new List<FacultyNode>();
        foreach (var faculty in faculties)
        {
            var isDean = deanFaculties.Contains(faculty.Id);
            var visibleDepartments = departments
                .Where(item => item.FacultyId == faculty.Id && (isDean || headDepartments.Contains(item.Id)))
                .Select(item => new DepartmentNode(
                    item.Id,
                    item.FacultyId,
                    item.Name,
                    assignments.Where(row => row.Role == ManagementRole.DepartmentHead && row.DepartmentId == item.Id).Select(row => new OrganizationUserRef(row.UserId, row.DisplayName)).ToList()))
                .ToList();
            var deans = assignments.Where(row => row.Role == ManagementRole.Dean && row.FacultyId == faculty.Id).Select(row => new OrganizationUserRef(row.UserId, row.DisplayName)).ToList();
            nodes.Add(new FacultyNode(faculty.Id, faculty.Name, isDean ? deans : [], visibleDepartments, years));
        }

        return new OrganizationResponse(nodes);
    }

    public async Task<AcademicYearNode> CreateAcademicYearAsync(CreateAcademicYearRequest request, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var name = request.Name.Trim();
        if (await dbContext.AcademicYears.AnyAsync(item => item.Name == name, cancellationToken)) throw new InvalidOperationException("Bu adla bir akademik yıl zaten kayıtlı.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (request.IsActive)
        {
            var active = await dbContext.AcademicYears.Where(item => item.IsActive).ToListAsync(cancellationToken);
            foreach (var item in active) item.IsActive = false;
        }

        var year = new AcademicYear { Id = Guid.NewGuid(), Name = name, IsActive = request.IsActive };
        dbContext.AcademicYears.Add(year);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AcademicYearNode(year.Id, year.Name, year.IsActive, []);
    }

    public async Task<TermNode?> CreateTermAsync(CreateTermRequest request, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var year = await dbContext.AcademicYears.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.AcademicYearId, cancellationToken);
        if (year is null) return null;
        if (await dbContext.Terms.AnyAsync(item => item.AcademicYearId == year.Id && item.Season == request.Season, cancellationToken)) throw new InvalidOperationException("Bu akademik yılda aynı dönem zaten tanımlı.");
        var term = new Term { Id = Guid.NewGuid(), AcademicYearId = year.Id, Season = request.Season, Status = TermStatus.Open };
        dbContext.Terms.Add(term);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new TermNode(term.Id, year.Id, year.Name, term.Season, term.Status);
    }

    public async Task<TermClosePreviewResponse?> GetClosePreviewAsync(Guid termId, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        if (!await dbContext.Terms.AnyAsync(item => item.Id == termId, cancellationToken)) return null;
        await EnsureDeanOverTermAsync(termId, cancellationToken);
        return new TermClosePreviewResponse(termId, await freezer.FindIncompleteAsync(termId, cancellationToken), await FindUnsubmittedAsync(termId, cancellationToken));
    }

    private async Task<IReadOnlyCollection<UnsubmittedCourseResponse>> FindUnsubmittedAsync(Guid termId, CancellationToken cancellationToken)
    {
        var courses = await dbContext.Courses.AsNoTracking()
            .Where(item => item.TermId == termId)
            .OrderBy(item => item.Code)
            .Select(item => new { item.Id, item.Code, item.Name, DepartmentName = item.Department.Name })
            .ToListAsync(cancellationToken);
        var ids = courses.Select(item => item.Id).ToList();
        var statuses = await dbContext.CourseReportSubmissions.AsNoTracking()
            .Where(item => ids.Contains(item.CourseId))
            .ToDictionaryAsync(item => item.CourseId, item => item.Status, cancellationToken);
        return courses
            .Select(item => new UnsubmittedCourseResponse(item.Id, item.Code, item.Name, item.DepartmentName, statuses.GetValueOrDefault(item.Id, ReportSubmissionStatus.Draft)))
            .Where(item => item.ReportStatus is ReportSubmissionStatus.Draft or ReportSubmissionStatus.RevisionRequested)
            .ToList();
    }

    public async Task<TermNode?> ChangeTermStatusAsync(Guid termId, ChangeTermStatusRequest request, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var term = await dbContext.Terms.Include(item => item.AcademicYear).SingleOrDefaultAsync(item => item.Id == termId, cancellationToken);
        if (term is null) return null;
        await EnsureDeanOverTermAsync(term.Id, cancellationToken);
        if (!IsAllowedTransition(term.Status, request.Status)) throw new InvalidOperationException($"Dönem durumu {StatusName(term.Status)} iken {StatusName(request.Status)} durumuna geçirilemez.");
        var previous = term.Status;
        var freezes = request.Status is TermStatus.Closed or TermStatus.Archived;
        IReadOnlyList<IncompleteCourseResponse> incomplete = freezes ? await freezer.FindIncompleteAsync(term.Id, cancellationToken) : [];
        if (incomplete.Count > 0 && !request.ConfirmIncomplete) throw new TermCloseConfirmationRequiredException(new TermClosePreviewResponse(term.Id, incomplete));
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        term.Status = request.Status;
        string? auditNote = null;
        if (freezes)
        {
            var frozenCourses = await freezer.FreezeAsync(term.Id, cancellationToken);
            if (frozenCourses > 0) auditNote = $"Dönem sonuçları sabitlendi ({frozenCourses} ders).";
            if (incomplete.Count > 0)
            {
                var courses = incomplete.Select(item => $"{item.Code} - {item.DepartmentName} ({string.Join(", ", item.MissingComponentNames)})");
                auditNote += $" Eksik veriyle sabitlenmesi onaylanan dersler: {string.Join("; ", courses)}.";
            }
        }
        else if (previous == TermStatus.Closed && request.Status == TermStatus.Open)
        {
            await freezer.ReleaseAsync(term.Id, cancellationToken);
            auditNote = "Dönem yeniden açıldı; sabitlenmiş dönem sonuçları kaldırıldı.";
        }
        await auditLog.WriteAsync(AuditActions.TermStatusChanged, "Term", term.Id, previous.ToString(), term.Status.ToString(), auditNote, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new TermNode(term.Id, term.AcademicYearId, term.AcademicYear.Name, term.Season, term.Status);
    }

    public async Task<DepartmentNode?> CreateDepartmentAsync(Guid facultyId, SaveDepartmentRequest request, CancellationToken cancellationToken)
    {
        if (!await dbContext.Faculties.AnyAsync(item => item.Id == facultyId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageFacultyAsync(facultyId, cancellationToken)) throw new UnauthorizedAccessException("Bu fakültede bölüm oluşturma yetkiniz yok.");
        var name = request.Name.Trim();
        if (await dbContext.Departments.AnyAsync(item => item.FacultyId == facultyId && item.Name == name, cancellationToken)) throw new InvalidOperationException("Bu fakültede aynı adlı bir bölüm zaten var.");
        var department = new Department { Id = Guid.NewGuid(), FacultyId = facultyId, Name = name };
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new DepartmentNode(department.Id, facultyId, department.Name, []);
    }

    public async Task<DepartmentNode?> RenameDepartmentAsync(Guid departmentId, SaveDepartmentRequest request, CancellationToken cancellationToken)
    {
        var department = await dbContext.Departments.SingleOrDefaultAsync(item => item.Id == departmentId, cancellationToken);
        if (department is null) return null;
        if (!await accessPolicy.CanManageDepartmentAsync(departmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümü yeniden adlandırma yetkiniz yok.");
        var name = request.Name.Trim();
        if (await dbContext.Departments.AnyAsync(item => item.Id != departmentId && item.FacultyId == department.FacultyId && item.Name == name, cancellationToken)) throw new InvalidOperationException("Bu fakültede aynı adlı bir bölüm zaten var.");
        department.Name = name;
        await dbContext.SaveChangesAsync(cancellationToken);
        var heads = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId)
            .Select(item => new OrganizationUserRef(item.UserId, item.User.DisplayName))
            .ToListAsync(cancellationToken);
        return new DepartmentNode(department.Id, department.FacultyId, department.Name, heads);
    }

    public async Task<RoleAssignmentResponse?> AssignDepartmentHeadAsync(Guid departmentId, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        if (!await dbContext.Departments.AnyAsync(item => item.Id == departmentId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageDepartmentAsync(departmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölüme başkan atama yetkiniz yok.");
        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.UserId && item.IsActive, cancellationToken);
        if (user is null) return null;
        if (await dbContext.RoleAssignments.AnyAsync(item => item.UserId == user.Id && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId, cancellationToken)) throw new InvalidOperationException("Bu kullanıcı zaten bölümün başkanı.");
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, user.Id, cancellationToken);
        var assignment = new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = departmentId };
        dbContext.RoleAssignments.Add(assignment);
        await auditLog.WriteAsync(AuditActions.DepartmentHeadAssigned, "Department", departmentId, null, $"UserId={user.Id}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new RoleAssignmentResponse(assignment.Id, user.Id, user.DisplayName, assignment.Role, null, departmentId);
    }

    public async Task<bool> RemoveDepartmentHeadAsync(Guid departmentId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await dbContext.Departments.AnyAsync(item => item.Id == departmentId, cancellationToken)) return false;
        if (!await accessPolicy.CanManageDepartmentAsync(departmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümün başkanını kaldırma yetkiniz yok.");
        var assignment = await dbContext.RoleAssignments.SingleOrDefaultAsync(item => item.UserId == userId && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId, cancellationToken);
        if (assignment is null) return false;
        dbContext.RoleAssignments.Remove(assignment);
        await auditLog.WriteAsync(AuditActions.DepartmentHeadRemoved, "Department", departmentId, $"UserId={userId}", null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<RoleAssignmentResponse?> GrantDeanAsync(Guid facultyId, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        if (!await dbContext.Faculties.AnyAsync(item => item.Id == facultyId, cancellationToken)) return null;
        if (!await accessPolicy.CanManageFacultyAsync(facultyId, cancellationToken)) throw new UnauthorizedAccessException("Bu fakültede Dekanlık yetkisi verme yetkiniz yok.");
        var user = await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.UserId && item.IsActive, cancellationToken);
        if (user is null) return null;
        if (await dbContext.RoleAssignments.AnyAsync(item => item.UserId == user.Id && item.Role == ManagementRole.Dean && item.FacultyId == facultyId, cancellationToken)) throw new InvalidOperationException("Bu kullanıcı zaten fakültenin Dekanlık yetkisine sahip.");
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, user.Id, cancellationToken);
        var assignment = new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = facultyId };
        dbContext.RoleAssignments.Add(assignment);
        await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", facultyId, null, $"UserId={user.Id}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new RoleAssignmentResponse(assignment.Id, user.Id, user.DisplayName, assignment.Role, facultyId, null);
    }

    public async Task<bool> RevokeDeanAsync(Guid facultyId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await dbContext.Faculties.AnyAsync(item => item.Id == facultyId, cancellationToken)) return false;
        if (!await accessPolicy.CanManageFacultyAsync(facultyId, cancellationToken)) throw new UnauthorizedAccessException("Bu fakültede Dekanlık yetkisini kaldırma yetkiniz yok.");
        var assignment = await dbContext.RoleAssignments.SingleOrDefaultAsync(item => item.UserId == userId && item.Role == ManagementRole.Dean && item.FacultyId == facultyId, cancellationToken);
        if (assignment is null) return false;
        var remaining = await dbContext.RoleAssignments.CountAsync(item => item.Role == ManagementRole.Dean && item.FacultyId == facultyId && item.UserId != userId && item.User.IsActive, cancellationToken);
        if (remaining == 0) throw new InvalidOperationException("Fakültenin son Dekanlık yetkisi kaldırılamaz.");
        if (currentUser.Get().Id == userId) throw new InvalidOperationException("Kendi Dekanlık yetkinizi kaldıramazsınız.");
        dbContext.RoleAssignments.Remove(assignment);
        await auditLog.WriteAsync(AuditActions.DeanRevoked, "Faculty", facultyId, $"UserId={userId}", null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task EnsureDeanAsync(CancellationToken cancellationToken)
    {
        if (!await accessPolicy.HasDeanScopeAsync(cancellationToken)) throw new UnauthorizedAccessException("Bu işlem için Dekanlık yetkisi gerekir.");
    }

    private async Task EnsureDeanOverTermAsync(Guid termId, CancellationToken cancellationToken)
    {
        var facultyIds = await dbContext.Courses
            .AsNoTracking()
            .Where(item => item.TermId == termId)
            .Select(item => item.Department.FacultyId)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var facultyId in facultyIds)
        {
            if (!await accessPolicy.CanManageFacultyAsync(facultyId, cancellationToken)) throw new UnauthorizedAccessException("Bu dönemde dersi olan her fakültede Dekanlık yetkiniz olmadan dönem durumunu değiştiremezsiniz.");
        }
    }

    private async Task<IReadOnlyCollection<AcademicYearNode>> LoadYearsAsync(CancellationToken cancellationToken)
    {
        var years = await dbContext.AcademicYears.AsNoTracking().Include(item => item.Terms).OrderByDescending(item => item.Name).ToListAsync(cancellationToken);
        return years
            .Select(year => new AcademicYearNode(
                year.Id,
                year.Name,
                year.IsActive,
                year.Terms.OrderBy(term => term.Season).Select(term => new TermNode(term.Id, year.Id, year.Name, term.Season, term.Status)).ToList()))
            .ToList();
    }

    private static bool IsAllowedTransition(TermStatus from, TermStatus to)
    {
        return (from, to) is (TermStatus.Open, TermStatus.Closed) or (TermStatus.Closed, TermStatus.Open) or (TermStatus.Closed, TermStatus.Archived);
    }

    private static string StatusName(TermStatus status) => status switch
    {
        TermStatus.Open => "Açık",
        TermStatus.Closed => "Kapalı",
        _ => "Arşiv"
    };
}
