// Yönetici panelinin kullanıcı, politika ve optik ayar işlemlerini yürütür.
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;

namespace SDS.Infrastructure.Services;

public sealed class AdminService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog) : IAdminService
{
    private readonly PasswordHasher<User> passwordHasher = new();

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

    public async Task<GradingPolicyResponse> GetGradingPolicyAsync(CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var policy = await GetOrCreatePolicyAsync(cancellationToken);
        return ToPolicyResponse(policy);
    }

    public async Task<GradingPolicyResponse> UpdateGradingPolicyAsync(UpdateGradingPolicyRequest request, CancellationToken cancellationToken)
    {
        var actor = await EnsureDeanAsync(cancellationToken);
        ValidatePolicy(request);
        var policy = await GetOrCreatePolicyAsync(cancellationToken);
        policy.AaMinimum = request.AaMinimum; policy.BaMinimum = request.BaMinimum; policy.BbMinimum = request.BbMinimum; policy.CbMinimum = request.CbMinimum; policy.CcMinimum = request.CcMinimum; policy.DcMinimum = request.DcMinimum; policy.MidtermWeight = request.MidtermWeight; policy.FinalWeight = request.FinalWeight; policy.MakeUpWeight = request.MakeUpWeight; policy.UpdatedAt = DateTime.UtcNow; policy.UpdatedByUserId = actor.Id;
        await auditLog.WriteAsync(AuditActions.GradingPolicyChanged, "GradingPolicy", policy.Id, null, $"Aa={policy.AaMinimum};Ba={policy.BaMinimum};Bb={policy.BbMinimum};Cb={policy.CbMinimum};Cc={policy.CcMinimum};Dc={policy.DcMinimum}", null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToPolicyResponse(policy);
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

    private async Task<GradingPolicy> GetOrCreatePolicyAsync(CancellationToken cancellationToken)
    {
        var policy = await dbContext.GradingPolicies.SingleOrDefaultAsync(cancellationToken);
        if (policy is not null) return policy;
        policy = new GradingPolicy { Id = Guid.NewGuid(), AaMinimum = 88, BaMinimum = 80, BbMinimum = 73, CbMinimum = 66, CcMinimum = 60, DcMinimum = 50, MidtermWeight = 40, FinalWeight = 60, MakeUpWeight = 60, UpdatedAt = DateTime.UtcNow };
        dbContext.GradingPolicies.Add(policy);
        await dbContext.SaveChangesAsync(cancellationToken);
        return policy;
    }

    private async Task<OpticalTemplate> GetDefaultOpticalTemplateAsync(CancellationToken cancellationToken)
    {
        return await dbContext.OpticalTemplates
            .AsNoTracking()
            .Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.IsDefault, cancellationToken)
            ?? throw new InvalidOperationException("Varsayılan optik şablon tanımlı değil. Önce bir optik şablonu varsayılan yapın.");
    }

    private static void ValidatePolicy(UpdateGradingPolicyRequest request)
    {
        if (!(request.AaMinimum > request.BaMinimum && request.BaMinimum > request.BbMinimum && request.BbMinimum > request.CbMinimum && request.CbMinimum > request.CcMinimum && request.CcMinimum > request.DcMinimum)) throw new ArgumentException("Harf notu aralıkları büyükten küçüğe sıralı ve çakışmasız olmalıdır.");
        if (request.MidtermWeight + request.FinalWeight != 100 || request.MakeUpWeight != request.FinalWeight) throw new ArgumentException("Vize ve final ağırlıkları toplamı 100 olmalı, bütünleme final ağırlığına eşit olmalıdır.");
    }

    private static string CreateTemporaryPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace("+", "A").Replace("/", "b").Replace("=", "9");
    private static ManagedUserResponse ToUserResponse(User user, string legacyRole) => new(user.Id, user.Username, user.DisplayName, user.PersonnelNumber, legacyRole, user.IsActive, user.MustChangePassword, user.DepartmentId);
    private static PasswordResetRequestResponse ToResetResponse(PasswordResetRequest item) => new(item.Id, item.UserId, item.User.DisplayName, item.User.Username, item.Status.ToString(), item.RequestedAt, item.ProcessedAt);
    private static GradingPolicyResponse ToPolicyResponse(GradingPolicy item) => new(item.Id, item.AaMinimum, item.BaMinimum, item.BbMinimum, item.CbMinimum, item.CcMinimum, item.DcMinimum, item.MidtermWeight, item.FinalWeight, item.MakeUpWeight, item.UpdatedAt);
    private static OpticalSystemSettingsResponse ToOpticalResponse(Guid templateId, OpticalTemplateVersion item) => new(templateId, item.StudentNumberStart, item.StudentNumberLength, item.StudentNameStart, item.StudentNameLength, item.BookletTypeStart, item.BookletTypeLength, item.ExamTypeStart, item.ExamTypeLength, item.AnswersStart, item.AnswersLength, OpticalEncodingNames.ToName(item.EncodingMode), item.CreatedAt);
}
