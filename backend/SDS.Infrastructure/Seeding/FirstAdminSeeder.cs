// Hiç kullanıcısı olmayan veritabanında yapılandırmadan ilk Dekanlık yöneticisini oluşturur.
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Seeding;

public sealed class FirstAdminSeeder(SdsDbContext dbContext, IConfiguration configuration, IAuditLog auditLog)
{
    private const int MinimumPasswordLength = 12;
    private const int MaximumUsernameLength = 64;
    private const string EmailPattern = @"\A[a-z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-z0-9-]+(\.[a-z0-9-]+)*\z";
    private const string MissingValues = "Veritabanında kullanıcı yok. İlk yönetici için Bootstrap__AdminUsername ve Bootstrap__AdminPassword tanımlayın.";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await dbContext.Users.AnyAsync(cancellationToken)) return;
        var username = ReadUsername();
        var password = ReadPassword();
        var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(dbContext, cancellationToken);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = username,
            FirstName = "Sistem",
            LastName = "Yöneticisi",
            DisplayName = "Sistem Yöneticisi",
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        dbContext.Users.Add(user);
        dbContext.RoleAssignments.Add(new RoleAssignment
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Role = ManagementRole.Dean,
            FacultyId = department.FacultyId
        });
        var context = new AuditContext(FacultyId: department.FacultyId);
        await auditLog.WriteAsync(AuditActions.UserCreated, "User", user.Id, null, "Role=Dean; Source=Bootstrap", null, cancellationToken, context);
        await auditLog.WriteAsync(AuditActions.DeanGranted, "Faculty", department.FacultyId, null, $"UserId={user.Id}", null, cancellationToken, context);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private string ReadUsername()
    {
        var username = configuration["Bootstrap:AdminUsername"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(username)) throw new InvalidOperationException(MissingValues);
        if (username.Length > MaximumUsernameLength || !Regex.IsMatch(username, EmailPattern))
        {
            throw new InvalidOperationException($"Bootstrap__AdminUsername e-posta biçiminde ve en çok {MaximumUsernameLength} karakter olmalıdır.");
        }

        return username;
    }

    private string ReadPassword()
    {
        var password = configuration["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(password)) throw new InvalidOperationException(MissingValues);
        if (PlaceholderSecrets.IsPlaceholder(password))
        {
            throw new InvalidOperationException("Bootstrap__AdminPassword örnek bir yer tutucu olamaz. Kendinize özgü bir şifre tanımlayın.");
        }

        if (password.Length < MinimumPasswordLength)
        {
            throw new InvalidOperationException($"Bootstrap__AdminPassword en az {MinimumPasswordLength} karakter olmalıdır.");
        }

        return password;
    }
}
