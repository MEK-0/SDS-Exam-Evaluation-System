// Yönetici panelinin kullanıcı, politika ve optik ayar işlemlerini yürütür.
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.GradingPolicies;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;

namespace SDS.Infrastructure.Services;

public sealed class AdminService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : IAdminService
{
    private readonly PasswordHasher<User> passwordHasher = new();
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<IReadOnlyCollection<ManagedUserResponse>> GetUsersAsync(string? search, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        var manageableIds = (await accessPolicy.GetManageableUserIdsAsync(cancellationToken)).ToList();
        var query = dbContext.Users.AsNoTracking().Where(item => manageableIds.Contains(item.Id));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var value = search.Trim().ToLower();
            query = query.Where(item => item.Username.ToLower().Contains(value) || item.DisplayName.ToLower().Contains(value) || (item.PersonnelNumber != null && item.PersonnelNumber.ToLower().Contains(value)));
        }
        var rows = await query
            .OrderBy(item => item.DisplayName)
            .Select(item => new
            {
                item.Id,
                item.Username,
                item.DisplayName,
                item.PersonnelNumber,
                item.IsActive,
                item.MustChangePassword,
                item.DepartmentId,
                IsDean = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.Dean),
                IsDepartmentHead = item.RoleAssignments.Any(assignment => assignment.Role == ManagementRole.DepartmentHead),
                IsStaff = item.CourseStaffAssignments.Any()
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new ManagedUserResponse(row.Id, row.Username, row.DisplayName, row.PersonnelNumber, RoleNames.DeriveLegacyRole(RoleResolver.Build(row.IsDean, row.IsDepartmentHead, row.IsStaff)), row.IsActive, row.MustChangePassword, row.DepartmentId))
            .ToList();
    }

    public async Task<CreateManagedUserResponse> CreateUserAsync(CreateManagedUserRequest request, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        var grantsDean = request.Role != UserRole.Instructor;
        var department = request.DepartmentId.HasValue
            ? await dbContext.Departments.SingleOrDefaultAsync(item => item.Id == request.DepartmentId.Value, cancellationToken) ?? throw new ArgumentException("Bölüm bulunamadı.")
            : await InstitutionDefaults.EnsureDefaultDepartmentAsync(dbContext, cancellationToken);
        Guid? userDepartmentId = grantsDean && !request.DepartmentId.HasValue ? null : department.Id;
        if (grantsDean && !await accessPolicy.CanManageFacultyAsync(department.FacultyId, cancellationToken)) throw new UnauthorizedAccessException("Dekanlık yetkisi yalnızca Dekanlık tarafından verilebilir.");
        if (userDepartmentId.HasValue && !await accessPolicy.CanAddUserToDepartmentAsync(userDepartmentId.Value, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümde kullanıcı oluşturma yetkiniz yok.");
        var username = request.Username.Trim().ToLowerInvariant();
        if (await dbContext.Users.AnyAsync(item => item.Username == username, cancellationToken)) throw new InvalidOperationException("Bu e-posta zaten kayıtlı.");
        if (!string.IsNullOrWhiteSpace(request.PersonnelNumber) && await dbContext.Users.AnyAsync(item => item.PersonnelNumber == request.PersonnelNumber.Trim(), cancellationToken)) throw new InvalidOperationException("Bu personel numarası zaten kayıtlı.");
        var user = new User { Id = Guid.NewGuid(), Username = username, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), DisplayName = $"{request.FirstName.Trim()} {request.LastName.Trim()}", PersonnelNumber = string.IsNullOrWhiteSpace(request.PersonnelNumber) ? null : request.PersonnelNumber.Trim(), IsActive = request.IsActive, MustChangePassword = true, DepartmentId = userDepartmentId, CreatedAt = DateTime.UtcNow };
        var temporaryPassword = CreateTemporaryPassword();
        user.PasswordHash = passwordHasher.HashPassword(user, temporaryPassword);
        dbContext.Users.Add(user);
        await auditLog.WriteAsync(AuditActions.UserCreated, "User", user.Id, null, $"Role={request.Role}", null, cancellationToken, new AuditContext(FacultyId: department.FacultyId));
        if (grantsDean)
        {
            dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = department.FacultyId });
            await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", department.FacultyId, null, $"UserId={user.Id}", null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return new CreateManagedUserResponse(ToUserResponse(user, RoleNames.DeriveLegacyRole(RoleResolver.Build(grantsDean, false, false))), temporaryPassword);
    }

    public async Task<ManagedUserResponse?> UpdateUserAsync(Guid userId, UpdateManagedUserRequest request, CancellationToken cancellationToken)
    {
        var actor = await EnsureAdministratorAsync(cancellationToken);
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null || !await accessPolicy.CanManageUserAsync(userId, cancellationToken)) return null;
        var username = request.Username.Trim().ToLowerInvariant();
        if (await dbContext.Users.AnyAsync(item => item.Id != userId && item.Username == username, cancellationToken)) throw new InvalidOperationException("Bu e-posta zaten kayıtlı.");
        var currentAssignments = await dbContext.RoleAssignments.Include(item => item.Department).Where(item => item.UserId == userId).ToListAsync(cancellationToken);
        var isManagement = currentAssignments.Count > 0;
        var requestedManagement = request.Role is UserRole.Admin or UserRole.AdminInstructor;
        var defaultFaculty = await InstitutionDefaults.EnsureDefaultFacultyAsync(dbContext, cancellationToken);
        if (requestedManagement != isManagement && !await accessPolicy.CanManageFacultyAsync(defaultFaculty.Id, cancellationToken)) throw new UnauthorizedAccessException("Yönetim rollerini yalnızca Dekanlık değiştirebilir.");
        if (request.DepartmentId.HasValue && request.DepartmentId != user.DepartmentId && !await accessPolicy.CanAddUserToDepartmentAsync(request.DepartmentId.Value, cancellationToken)) throw new UnauthorizedAccessException("Kullanıcıyı bu bölüme taşıma yetkiniz yok.");
        if (user.Id == actor.Id && (!request.IsActive || !requestedManagement)) throw new InvalidOperationException("Kendi yönetici yetkinizi veya hesabınızı pasifleştiremezsiniz.");
        if (isManagement && (!request.IsActive || !requestedManagement) && await dbContext.Users.CountAsync(item => item.IsActive && item.RoleAssignments.Any(), cancellationToken) <= 1) throw new InvalidOperationException("Son aktif sistem yöneticisinin yetkisi kaldırılamaz.");
        if (!string.IsNullOrWhiteSpace(request.PersonnelNumber) && await dbContext.Users.AnyAsync(item => item.Id != userId && item.PersonnelNumber == request.PersonnelNumber.Trim(), cancellationToken)) throw new InvalidOperationException("Bu personel numarası zaten kayıtlı.");
        var revoked = !requestedManagement && isManagement
            ? await ResolveRevocationsAsync(currentAssignments, request, cancellationToken)
            : [];
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.Username = username;
        user.DisplayName = $"{user.FirstName} {user.LastName}";
        user.PersonnelNumber = string.IsNullOrWhiteSpace(request.PersonnelNumber) ? null : request.PersonnelNumber.Trim();
        user.IsActive = request.IsActive;
        if (request.DepartmentId.HasValue) user.DepartmentId = request.DepartmentId;
        foreach (var assignment in revoked) await WriteRoleRevokedAuditAsync(assignment, request.Reason!.Trim(), cancellationToken);
        dbContext.RoleAssignments.RemoveRange(revoked);

        if (requestedManagement && !isManagement)
        {
            await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, user.Id, cancellationToken);
            dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = defaultFaculty.Id });
            await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", defaultFaculty.Id, null, $"UserId={user.Id}", null, cancellationToken);
        }
        var roleAudited = revoked.Count > 0 || requestedManagement && !isManagement;
        if (!roleAudited) await auditLog.WriteAsync(AuditActions.UserUpdated, "User", user.Id, null, $"Role={request.Role};IsActive={request.IsActive}", string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var roles = await RoleResolver.ResolveAsync(dbContext, user.Id, cancellationToken);
        return ToUserResponse(user, RoleNames.DeriveLegacyRole(roles));
    }

    public async Task<IReadOnlyCollection<UserRoleAssignmentResponse>?> GetUserRoleAssignmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        if (!await accessPolicy.CanManageUserAsync(userId, cancellationToken)) return null;
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var rows = await dbContext.RoleAssignments
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .Include(item => item.Faculty)
            .Include(item => item.Department)
            .ToListAsync(cancellationToken);
        return rows
            .Where(item => IsAssignmentInScope(item, scope))
            .OrderBy(item => item.Role)
            .Select(item => new UserRoleAssignmentResponse(item.Id, item.Role.ToString(), item.FacultyId, item.Faculty?.Name, item.DepartmentId, item.Department?.Name))
            .ToList();
    }

    public async Task<IReadOnlyCollection<ManagedCourseResponse>> GetUserCoursesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        if (!await dbContext.Users.AnyAsync(item => item.Id == userId, cancellationToken)) throw new ArgumentException("Kullanıcı bulunamadı.");
        if (!await accessPolicy.CanManageUserAsync(userId, cancellationToken)) throw new UnauthorizedAccessException("Bu kullanıcının ders atamalarını görüntüleme yetkiniz yok.");
        var readableCourseIds = await accessPolicy.GetReadableCourseIdsAsync(cancellationToken) ?? [];
        return await dbContext.Courses.AsNoTracking().Where(item => readableCourseIds.Contains(item.Id)).OrderBy(item => item.Code).Select(item => new ManagedCourseResponse(item.Id, item.Code, item.Name, item.Staff.Any(instructor => instructor.UserId == userId))).ToListAsync(cancellationToken);
    }

    public async Task<bool> AssignCourseAsync(Guid userId, Guid courseId, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null) return false;
        if (!await dbContext.Courses.AnyAsync(item => item.Id == courseId, cancellationToken)) return false;
        if (!await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken)) return false;
        await SystemAdminExclusion.EnsureNotSystemAdminAsync(dbContext, userId, cancellationToken);
        if (!await dbContext.CourseStaff.AnyAsync(item => item.UserId == userId && item.CourseId == courseId, cancellationToken))
        {
            dbContext.CourseStaff.Add(new CourseStaff { UserId = userId, CourseId = courseId, Kind = CourseStaffKind.Responsible, AssignedByUserId = currentUser.Get().Id, CreatedAt = DateTime.UtcNow });
            await auditLog.WriteAsync(AuditActions.ResponsibleAssigned, "Course", courseId, null, $"UserId={userId}", null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RemoveCourseAsync(Guid userId, Guid courseId, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        if (!await accessPolicy.CanManageCourseResponsiblesAsync(courseId, cancellationToken)) return false;
        var assignment = await dbContext.CourseStaff.SingleOrDefaultAsync(item => item.UserId == userId && item.CourseId == courseId, cancellationToken);
        if (assignment is null) return false;
        dbContext.CourseStaff.Remove(assignment);
        var removedAction = assignment.Kind == CourseStaffKind.Assistant ? AuditActions.AssistantRemoved : AuditActions.ResponsibleRemoved;
        await auditLog.WriteAsync(removedAction, "Course", courseId, $"UserId={userId}", null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyCollection<PasswordResetRequestResponse>> GetPasswordResetRequestsAsync(string? status, CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(cancellationToken);
        var manageableIds = (await accessPolicy.GetManageableUserIdsAsync(cancellationToken)).ToList();
        var query = dbContext.PasswordResetRequests.AsNoTracking().Include(item => item.User).Where(item => manageableIds.Contains(item.UserId));
        if (Enum.TryParse<PasswordResetRequestStatus>(status, true, out var parsed)) query = query.Where(item => item.Status == parsed);
        return await query.OrderByDescending(item => item.RequestedAt).Select(item => new PasswordResetRequestResponse(item.Id, item.UserId, item.User.DisplayName, item.User.Username, item.Status.ToString(), item.RequestedAt, item.ProcessedAt)).ToListAsync(cancellationToken);
    }

    public async Task<PasswordResetApprovalResponse> ApprovePasswordResetAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var actor = await EnsureAdministratorAsync(cancellationToken);
        var request = await dbContext.PasswordResetRequests.Include(item => item.User).SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken) ?? throw new ArgumentException("Şifre sıfırlama talebi bulunamadı.");
        if (!await accessPolicy.CanManageUserAsync(request.UserId, cancellationToken)) throw new UnauthorizedAccessException("Bu kullanıcının şifre sıfırlama talebini işleme yetkiniz yok.");
        if (request.Status != PasswordResetRequestStatus.Pending) throw new InvalidOperationException("Bu talep daha önce sonuçlandırılmış.");
        var temporaryPassword = CreateTemporaryPassword();
        request.User.PasswordHash = passwordHasher.HashPassword(request.User, temporaryPassword);
        request.User.MustChangePassword = true;
        request.Status = PasswordResetRequestStatus.Approved;
        request.ProcessedAt = DateTime.UtcNow;
        request.ProcessedByUserId = actor.Id;
        await auditLog.WriteAsync(AuditActions.PasswordResetApproved, "User", request.UserId, null, null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new PasswordResetApprovalResponse(ToResetResponse(request), temporaryPassword);
    }

    public async Task<PasswordResetRequestResponse?> RejectPasswordResetAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var actor = await EnsureAdministratorAsync(cancellationToken);
        var request = await dbContext.PasswordResetRequests.Include(item => item.User).SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null) return null;
        if (!await accessPolicy.CanManageUserAsync(request.UserId, cancellationToken)) throw new UnauthorizedAccessException("Bu kullanıcının şifre sıfırlama talebini işleme yetkiniz yok.");
        if (request.Status != PasswordResetRequestStatus.Pending) throw new InvalidOperationException("Bu talep daha önce sonuçlandırılmış.");
        request.Status = PasswordResetRequestStatus.Rejected;
        request.ProcessedAt = DateTime.UtcNow;
        request.ProcessedByUserId = actor.Id;
        await auditLog.WriteAsync(AuditActions.PasswordResetRejected, "User", request.UserId, null, null, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResetResponse(request);
    }

    public Task<GradingPolicyResponse> GetGradingPolicyAsync(CancellationToken cancellationToken) => GetGradingPolicyAsync(null, null, cancellationToken);

    public async Task<GradingPolicyResponse> GetGradingPolicyAsync(Guid? facultyId, Guid? termId, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var resolvedFacultyId = await ResolveDeanFacultyAsync(facultyId, cancellationToken);
        var effectiveTermId = termId ?? await FindDefaultTermIdAsync(cancellationToken);
        var snapshot = effectiveTermId.HasValue
            ? await policies.GetForTermAsync(resolvedFacultyId, effectiveTermId.Value, cancellationToken)
            : GradingPolicySnapshot.Default(resolvedFacultyId);
        return await ToPolicyResponseAsync(snapshot, cancellationToken);
    }

    public async Task<IReadOnlyCollection<GradingPolicyResponse>> GetGradingPolicyVersionsAsync(Guid? facultyId, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var resolvedFacultyId = await ResolveDeanFacultyAsync(facultyId, cancellationToken);
        var versions = await policies.GetVersionsAsync(resolvedFacultyId, cancellationToken);
        var responses = new List<GradingPolicyResponse>();
        foreach (var version in versions) responses.Add(await ToPolicyResponseAsync(version, cancellationToken));
        return responses;
    }

    public async Task<GradingPolicyResponse> UpdateGradingPolicyAsync(UpdateGradingPolicyRequest request, CancellationToken cancellationToken)
    {
        var actor = await EnsureDeanAsync(cancellationToken);
        var facultyId = await ResolveDeanFacultyAsync(request.FacultyId, cancellationToken);
        ValidatePolicy(request);
        var reason = RequirePolicyReason(request.Reason);
        if (!Enum.IsDefined(request.MakeUpPolicy)) throw new ArgumentException("Geçersiz bütünleme politikası.");
        var effectiveTermId = request.EffectiveTermId ?? await FindDefaultTermIdAsync(cancellationToken)
            ?? throw new InvalidOperationException("Not kuralı sürümünün yürürlüğe girebileceği açık bir dönem yok.");
        await EnsureTermsOpenFromAsync(effectiveTermId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var current = await policies.GetForTermAsync(facultyId, effectiveTermId, cancellationToken);
        var previous = (await policies.GetVersionsAsync(facultyId, cancellationToken)).FirstOrDefault();
        var version = new GradingPolicyVersion
        {
            Id = Guid.NewGuid(),
            FacultyId = facultyId,
            VersionNo = (previous?.VersionNo ?? 0) + 1,
            EffectiveTermId = effectiveTermId,
            AaMinimum = request.AaMinimum,
            BaMinimum = request.BaMinimum,
            BbMinimum = request.BbMinimum,
            CbMinimum = request.CbMinimum,
            CcMinimum = request.CcMinimum,
            DcMinimum = request.DcMinimum,
            MidtermWeight = request.MidtermWeight,
            FinalWeight = request.FinalWeight,
            MakeUpWeight = request.MakeUpWeight,
            MakeUpPolicy = request.MakeUpPolicy,
            OutcomeSuccessThreshold = request.OutcomeSuccessThreshold ?? current.OutcomeSuccessThreshold,
            Reason = reason,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = actor.Id
        };
        dbContext.GradingPolicyVersions.Add(version);
        var oldValue = previous is null ? null : DescribePolicy(previous.VersionNo, previous.Thresholds.Aa, previous.Thresholds.Ba, previous.Thresholds.Bb, previous.Thresholds.Cb, previous.Thresholds.Cc, previous.Thresholds.Dc, previous.MidtermWeight, previous.FinalWeight, previous.MakeUpPolicy)
            + DescribeOutcomeThreshold(previous.OutcomeSuccessThreshold);
        var newValue = DescribePolicy(version.VersionNo, version.AaMinimum, version.BaMinimum, version.BbMinimum, version.CbMinimum, version.CcMinimum, version.DcMinimum, version.MidtermWeight, version.FinalWeight, version.MakeUpPolicy)
            + DescribeOutcomeThreshold(version.OutcomeSuccessThreshold);
        await auditLog.WriteAsync(AuditActions.GradingPolicyChanged, "GradingPolicyVersion", version.Id, oldValue, newValue, reason, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var snapshot = (await policies.GetVersionsAsync(facultyId, cancellationToken)).Single(item => item.VersionId == version.Id);
        return await ToPolicyResponseAsync(snapshot, cancellationToken);
    }

    public async Task<OpticalSystemSettingsResponse> GetOpticalSettingsAsync(CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var template = await GetDefaultOpticalTemplateAsync(cancellationToken);
        return ToOpticalResponse(template.Id, template.Versions.OrderByDescending(item => item.VersionNo).First());
    }

    public async Task<OpticalSystemSettingsResponse> UpdateOpticalSettingsAsync(UpdateOpticalSystemSettingsRequest request, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var encodingMode = OpticalEncodingNames.Parse(request.EncodingName);
        var template = await GetDefaultOpticalTemplateAsync(cancellationToken);
        var current = template.Versions.OrderByDescending(item => item.VersionNo).First();
        var saveRequest = new SaveOpticalTemplateRequest
        {
            Name = template.Name,
            StudentNumberStart = request.StudentNumberStart,
            StudentNumberLength = request.StudentNumberLength,
            StudentNameStart = request.StudentNameStart,
            StudentNameLength = request.StudentNameLength,
            BookletTypeStart = request.BookletTypeStart,
            BookletTypeLength = request.BookletTypeLength,
            ExamTypeStart = request.ExamTypeStart,
            ExamTypeLength = request.ExamTypeLength,
            AnswersStart = request.AnswersStart,
            AnswersLength = request.AnswersLength,
            BlankMarkChar = current.BlankMarkChar,
            DoubleMarkChar = current.DoubleMarkChar,
            EncodingMode = encodingMode
        };
        var templateService = new OpticalTemplateService(dbContext, currentUser, accessPolicy, auditLog);
        var updated = await templateService.UpdateAsync(template.Id, saveRequest, cancellationToken)
            ?? throw new InvalidOperationException("Varsayılan optik şablon bulunamadı.");
        var version = updated.CurrentVersion;
        return new OpticalSystemSettingsResponse(
            updated.Id,
            version.StudentNumberStart,
            version.StudentNumberLength,
            version.StudentNameStart,
            version.StudentNameLength,
            version.BookletTypeStart,
            version.BookletTypeLength,
            version.ExamTypeStart,
            version.ExamTypeLength,
            version.AnswersStart,
            version.AnswersLength,
            OpticalEncodingNames.ToName(version.EncodingMode),
            version.CreatedAt);
    }

    public async Task<bool> CreatePasswordResetRequestAsync(string username, CancellationToken cancellationToken)
    {
        var normalized = username.Trim().ToLowerInvariant();
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Username == normalized && item.IsActive, cancellationToken);
        if (user is null) return true;
        if (!await dbContext.PasswordResetRequests.AnyAsync(item => item.UserId == user.Id && item.Status == PasswordResetRequestStatus.Pending, cancellationToken)) dbContext.PasswordResetRequests.Add(new PasswordResetRequest { Id = Guid.NewGuid(), UserId = user.Id, Status = PasswordResetRequestStatus.Pending, RequestedAt = DateTime.UtcNow });
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<User> EnsureAdministratorAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id ?? throw new UnauthorizedAccessException("Oturum bulunamadı.");
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId && item.IsActive, cancellationToken) ?? throw new UnauthorizedAccessException("Kullanıcı bulunamadı.");
        if (!await accessPolicy.HasManagementScopeAsync(cancellationToken)) throw new UnauthorizedAccessException("Bu işlem için yönetici yetkisi gerekir.");
        return user;
    }

    private async Task<User> EnsureDeanAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id ?? throw new UnauthorizedAccessException("Oturum bulunamadı.");
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId && item.IsActive, cancellationToken) ?? throw new UnauthorizedAccessException("Kullanıcı bulunamadı.");
        if (!await accessPolicy.HasDeanScopeAsync(cancellationToken)) throw new UnauthorizedAccessException("Bu işlem için Dekanlık yetkisi gerekir.");
        return user;
    }

    private async Task<List<RoleAssignment>> ResolveRevocationsAsync(List<RoleAssignment> currentAssignments, UpdateManagedUserRequest request, CancellationToken cancellationToken)
    {
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var inScope = currentAssignments.Where(item => IsAssignmentInScope(item, scope)).ToList();
        if (inScope.Count == 0) throw new InvalidOperationException("Kullanıcının yönetim kapsamınız içinde kaldırılabilecek bir yönetim ataması yok.");
        var ids = request.RevokedAssignmentIds?.Distinct().ToList() ?? [];
        if (ids.Count == 0 || string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InvalidOperationException($"Bu işlem kullanıcının {inScope.Count} yönetim atamasını kaldırabilir. Hiçbir atama silinmedi; devam etmek için kaldırılacak atamaları seçin ve gerekçe yazın.");
        }

        var rejected = ids.Count(id => inScope.All(item => item.Id != id));
        if (rejected > 0) throw new InvalidOperationException($"Seçilen {rejected} atama bu kullanıcıya ait değil ya da yönetim kapsamınız dışında. Hiçbir atama silinmedi.");
        return inScope.Where(item => ids.Contains(item.Id)).ToList();
    }

    private static bool IsAssignmentInScope(RoleAssignment assignment, ManagementScope scope)
    {
        var facultyId = assignment.FacultyId ?? assignment.Department?.FacultyId;
        if (facultyId.HasValue && scope.DeanFacultyIds.Contains(facultyId.Value)) return true;
        return assignment.Role == ManagementRole.DepartmentHead && assignment.DepartmentId.HasValue && scope.HeadDepartmentIds.Contains(assignment.DepartmentId.Value);
    }

    private async Task WriteRoleRevokedAuditAsync(RoleAssignment assignment, string reason, CancellationToken cancellationToken)
    {
        if (assignment.Role == ManagementRole.Dean)
        {
            var oldValue = $"UserId={assignment.UserId};Role=Dean;FacultyId={assignment.FacultyId}";
            await auditLog.WriteAsync(AuditActions.DeanRevoked, "Faculty", assignment.FacultyId, oldValue, null, reason, cancellationToken);
        }
        else
        {
            var oldValue = $"UserId={assignment.UserId};Role=DepartmentHead;DepartmentId={assignment.DepartmentId}";
            await auditLog.WriteAsync(AuditActions.DepartmentHeadRemoved, "Department", assignment.DepartmentId, oldValue, null, reason, cancellationToken);
        }
    }

    private async Task<Guid> ResolveDeanFacultyAsync(Guid? facultyId, CancellationToken cancellationToken)
    {
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var deanFaculties = scope.DeanFacultyIds.ToList();
        if (facultyId.HasValue)
        {
            if (!deanFaculties.Contains(facultyId.Value)) throw new UnauthorizedAccessException("Bu fakültenin not kuralını yönetme yetkiniz yok.");
            return facultyId.Value;
        }
        if (deanFaculties.Count == 0) throw new UnauthorizedAccessException("Bu işlem için Dekanlık yetkisi gerekir.");
        if (deanFaculties.Count > 1) throw new ArgumentException("Birden fazla fakültede Dekanlık yetkiniz var; not kuralı için fakülteyi belirtin.");
        return deanFaculties[0];
    }

    private async Task<Guid?> FindDefaultTermIdAsync(CancellationToken cancellationToken)
    {
        var terms = await dbContext.Terms.AsNoTracking().Include(item => item.AcademicYear).ToListAsync(cancellationToken);
        var open = terms.Where(item => item.Status == TermStatus.Open).OrderBy(item => item.AcademicYear.Name, StringComparer.Ordinal).ThenBy(item => item.Season).FirstOrDefault();
        return open?.Id;
    }

    private async Task EnsureTermsOpenFromAsync(Guid effectiveTermId, CancellationToken cancellationToken)
    {
        var terms = await dbContext.Terms.AsNoTracking().Include(item => item.AcademicYear).ToListAsync(cancellationToken);
        var effective = terms.SingleOrDefault(item => item.Id == effectiveTermId) ?? throw new KeyNotFoundException("Yürürlük dönemi bulunamadı.");
        var effectiveKey = TermOrdering.Key(effective);
        var blocked = terms.Where(item => TermOrdering.Compare(TermOrdering.Key(item), effectiveKey) >= 0 && item.Status != TermStatus.Open).ToList();
        if (blocked.Count > 0) throw new InvalidOperationException("Seçilen yürürlük dönemi ya da sonrasındaki bir dönem kapalı veya arşivlenmiş olduğundan not kuralı sürümü eklenemez. Kapalı ve arşivlenmiş dönemlerin sonuçları değiştirilemez.");
    }

    private static string RequirePolicyReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Not kuralı sürümü için gerekçe girilmelidir.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Gerekçe en fazla 1000 karakter olabilir.");
        return trimmed;
    }

    private static string DescribePolicy(int versionNo, decimal aa, decimal ba, decimal bb, decimal cb, decimal cc, decimal dc, decimal midterm, decimal final, MakeUpPolicy makeUp)
    {
        return $"Sürüm={versionNo};Aa={aa};Ba={ba};Bb={bb};Cb={cb};Cc={cc};Dc={dc};Vize={midterm};Final={final};Bütünleme={makeUp}";
    }

    private static string DescribeOutcomeThreshold(decimal threshold) => $";ÇıktıEşiği={threshold:0.##}";

    private async Task<GradingPolicyResponse> ToPolicyResponseAsync(GradingPolicySnapshot item, CancellationToken cancellationToken)
    {
        var facultyName = await dbContext.Faculties.AsNoTracking().Where(faculty => faculty.Id == item.FacultyId).Select(faculty => faculty.Name).SingleOrDefaultAsync(cancellationToken) ?? string.Empty;
        var termName = string.Empty;
        if (item.EffectiveTermId.HasValue)
        {
            var term = await dbContext.Terms.AsNoTracking().Include(value => value.AcademicYear).SingleAsync(value => value.Id == item.EffectiveTermId.Value, cancellationToken);
            termName = $"{term.AcademicYear.Name} {(term.Season == TermSeason.Fall ? "Güz" : "Bahar")}";
        }
        var creatorName = string.Empty;
        if (item.CreatedByUserId.HasValue) creatorName = await dbContext.Users.AsNoTracking().Where(user => user.Id == item.CreatedByUserId.Value).Select(user => user.DisplayName).SingleOrDefaultAsync(cancellationToken) ?? string.Empty;
        var thresholds = item.Thresholds;
        return new GradingPolicyResponse(item.VersionId ?? Guid.Empty, thresholds.Aa, thresholds.Ba, thresholds.Bb, thresholds.Cb, thresholds.Cc, thresholds.Dc, item.MidtermWeight, item.FinalWeight, item.MakeUpWeight, item.CreatedAt ?? DateTime.MinValue, item.FacultyId, facultyName, item.VersionNo, item.EffectiveTermId, termName, item.MakeUpPolicy, item.Reason, creatorName, item.OutcomeSuccessThreshold);
    }

    private async Task<OpticalTemplate> GetDefaultOpticalTemplateAsync(CancellationToken cancellationToken)
    {
        var deanFaculties = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds.ToList();
        Guid? facultyId = deanFaculties.Count == 1 ? deanFaculties[0] : null;
        return await dbContext.OpticalTemplates
            .AsNoTracking()
            .Include(item => item.Versions)
            .Where(item => item.IsDefault && (item.FacultyId == null || item.FacultyId == facultyId))
            .OrderBy(item => item.FacultyId == null)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Varsayılan optik şablon tanımlı değil. Önce bir optik şablonu varsayılan yapın.");
    }

    private static void ValidatePolicy(UpdateGradingPolicyRequest request)
    {
        if (request.OutcomeSuccessThreshold is < 0 or > 100) throw new ArgumentException("Öğrenme çıktısı başarı eşiği 0 ile 100 arasında olmalıdır.");
        if (!(request.AaMinimum > request.BaMinimum && request.BaMinimum > request.BbMinimum && request.BbMinimum > request.CbMinimum && request.CbMinimum > request.CcMinimum && request.CcMinimum > request.DcMinimum)) throw new ArgumentException("Harf notu aralıkları büyükten küçüğe sıralı ve çakışmasız olmalıdır.");
        if (request.MidtermWeight + request.FinalWeight != 100 || request.MakeUpWeight != request.FinalWeight) throw new ArgumentException("Vize ve final ağırlıkları toplamı 100 olmalı, bütünleme final ağırlığına eşit olmalıdır.");
    }

    internal static string CreateTemporaryPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace("+", "A").Replace("/", "b").Replace("=", "9");
    private static ManagedUserResponse ToUserResponse(User user, string legacyRole) => new(user.Id, user.Username, user.DisplayName, user.PersonnelNumber, legacyRole, user.IsActive, user.MustChangePassword, user.DepartmentId);
    private static PasswordResetRequestResponse ToResetResponse(PasswordResetRequest item) => new(item.Id, item.UserId, item.User.DisplayName, item.User.Username, item.Status.ToString(), item.RequestedAt, item.ProcessedAt);
    private static OpticalSystemSettingsResponse ToOpticalResponse(Guid templateId, OpticalTemplateVersion item) => new(templateId, item.StudentNumberStart, item.StudentNumberLength, item.StudentNameStart, item.StudentNameLength, item.BookletTypeStart, item.BookletTypeLength, item.ExamTypeStart, item.ExamTypeLength, item.AnswersStart, item.AnswersLength, OpticalEncodingNames.ToName(item.EncodingMode), item.CreatedAt);
}
