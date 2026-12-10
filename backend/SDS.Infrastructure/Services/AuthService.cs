// Kimlik doğrulama ve JWT token üretimini gerçekleştirir.
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using SDS.Application.Auth;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class AuthService(SdsDbContext dbContext, IConfiguration configuration, IIdentityProvider identityProvider, IAuditLog auditLog) : IAuthService
{
    private readonly PasswordHasher<User> passwordHasher = new();

    public AuthService(SdsDbContext dbContext, IConfiguration configuration)
        : this(dbContext, configuration, new LocalPasswordIdentityProvider(dbContext), new AuditLog(dbContext, new AnonymousUser()))
    {
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var identity = await identityProvider.AuthenticateAsync(request.Username, request.Password, cancellationToken);
        var user = identity is null
            ? null
            : await dbContext.Users.SingleOrDefaultAsync(item => item.Id == identity.UserId && item.IsActive, cancellationToken);
        if (user is null)
        {
            await WriteLoginFailureAsync(request.Username, cancellationToken);
            return null;
        }
        await auditLog.WriteAsync(AuditActions.LoginSucceeded, "User", user.Id, null, null, null, cancellationToken, new AuditContext(ActorUserId: user.Id));
        await dbContext.SaveChangesAsync(cancellationToken);
        var expiresAt = DateTime.UtcNow.AddMinutes(GetExpirationMinutes());
        var roles = await RoleResolver.ResolveAsync(dbContext, user.Id, cancellationToken);
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new(ClaimTypes.Name, user.Username) };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(GetRequiredSetting("Jwt:Key")));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(GetRequiredSetting("Jwt:Issuer"), GetRequiredSetting("Jwt:Audience"), claims, expires: expiresAt, signingCredentials: credentials);
        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), expiresAt, user.MustChangePassword, await ToResponseAsync(user, roles, cancellationToken));
    }

    public async Task<bool> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null || passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed) return false;
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;
        await auditLog.WriteAsync(AuditActions.PasswordChanged, "User", user.Id, null, null, null, cancellationToken, new AuditContext(ActorUserId: user.Id));
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserResponse?> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null) return null;
        return await ToResponseAsync(user, await RoleResolver.ResolveAsync(dbContext, user.Id, cancellationToken), cancellationToken);
    }

    private async Task WriteLoginFailureAsync(string username, CancellationToken cancellationToken)
    {
        var normalized = username.Trim().ToLowerInvariant();
        var knownUserId = await dbContext.Users.AsNoTracking().Where(item => item.Username == normalized).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        await auditLog.WriteAsync(AuditActions.LoginFailed, "User", knownUserId, null, null, null, cancellationToken, new AuditContext(ActorUserId: knownUserId));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private sealed class AnonymousUser : ICurrentUser
    {
        public CurrentUser Get() => new(null, null);
    }

    private string GetRequiredSetting(string key) => configuration[key] ?? throw new InvalidOperationException($"{key} yapılandırması bulunamadı.");
    private int GetExpirationMinutes() => int.TryParse(configuration["Jwt:ExpirationMinutes"], out var value) ? value : 30;
    private async Task<UserResponse> ToResponseAsync(User user, IReadOnlyList<string> roles, CancellationToken cancellationToken)
    {
        var assignments = await dbContext.RoleAssignments.AsNoTracking().Where(item => item.UserId == user.Id).ToListAsync(cancellationToken);
        var departments = assignments.Where(item => item.Role == ManagementRole.DepartmentHead && item.DepartmentId.HasValue).Select(item => item.DepartmentId!.Value).Distinct().ToList();
        var faculties = assignments.Where(item => item.Role == ManagementRole.Dean && item.FacultyId.HasValue).Select(item => item.FacultyId!.Value).Distinct().ToList();
        var departmentNames = await dbContext.Departments.AsNoTracking()
            .Where(item => departments.Contains(item.Id))
            .OrderBy(item => item.Name)
            .Select(item => item.Name)
            .ToListAsync(cancellationToken);
        return new UserResponse(user.Id, user.Username, user.DisplayName, RoleNames.DeriveLegacyRole(roles), user.MustChangePassword, roles, user.DepartmentId, departments, faculties, departmentNames);
    }
}
