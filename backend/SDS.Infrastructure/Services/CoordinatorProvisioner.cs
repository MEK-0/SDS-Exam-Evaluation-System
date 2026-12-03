// Bölüm kataloğundaki koordinatörlere hesap açar veya mevcut hesaplarını katalog derslerine bağlar.
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record FixedCredential(string Username, string Password);

internal sealed record ProvisionResult(IReadOnlyList<CoordinatorAccountResponse> Created, IReadOnlyList<string> Linked, int LinkedCourseCount);

internal static class CoordinatorProvisioner
{
    private const int NamePartLength = 80;
    private const int DisplayNameLength = 160;

    public static async Task<List<CatalogCourse>> LoadCoursesAsync(SdsDbContext dbContext, Guid departmentId, CancellationToken cancellationToken)
    {
        return await dbContext.CatalogCourses
            .Where(item => item.DepartmentId == departmentId && item.IsActive)
            .ToListAsync(cancellationToken);
    }

    public static IReadOnlyList<MissingCoordinatorResponse> Roster(IEnumerable<CatalogCourse> courses)
    {
        return CoordinatorRoster.Group(courses.Select(item => new CoordinatorSource(item.Code, item.CoordinatorUsername, item.CoordinatorName)));
    }

    public static async Task<ProvisionResult> ProvisionAsync(
        SdsDbContext dbContext,
        IAuditLog auditLog,
        Guid departmentId,
        Guid facultyId,
        IReadOnlyCollection<string>? requestedUsernames,
        FixedCredential? fixedCredential,
        CancellationToken cancellationToken)
    {
        var courses = await LoadCoursesAsync(dbContext, departmentId, cancellationToken);
        var selected = Select(Roster(courses), requestedUsernames);
        var usernames = selected.Select(item => item.Username).ToList();
        var users = await dbContext.Users
            .Where(item => usernames.Contains(item.Username))
            .ToDictionaryAsync(item => item.Username, StringComparer.Ordinal, cancellationToken);
        var hasher = new PasswordHasher<User>();
        var created = new List<CoordinatorAccountResponse>();
        var linked = new List<string>();
        var linkedCourseCount = 0;
        foreach (var coordinator in selected)
        {
            var isNew = !users.TryGetValue(coordinator.Username, out var user);
            if (isNew)
            {
                var isFixed = fixedCredential is not null && fixedCredential.Username == coordinator.Username;
                var password = isFixed ? fixedCredential!.Password : AdminService.CreateTemporaryPassword();
                user = CreateUser(coordinator, departmentId, !isFixed);
                user.PasswordHash = hasher.HashPassword(user, password);
                dbContext.Users.Add(user);
                created.Add(new CoordinatorAccountResponse(user.Id, user.Username, user.DisplayName, isFixed ? null : password));
                await auditLog.WriteAsync(AuditActions.UserCreated, "User", user.Id, null, "Role=Instructor; Source=Coordinator", null, cancellationToken, new AuditContext(FacultyId: facultyId));
            }
            if (!user!.IsActive) continue;
            var changed = Link(courses, coordinator, user.Id);
            linkedCourseCount += changed;
            if (isNew || changed == 0) continue;
            linked.Add(user.Username);
            await auditLog.WriteAsync(AuditActions.CoordinatorLinked, "Department", departmentId, null, $"UserId={user.Id}; Courses={changed}", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        }
        return new ProvisionResult(created, linked, linkedCourseCount);
    }

    private static IReadOnlyList<MissingCoordinatorResponse> Select(IReadOnlyList<MissingCoordinatorResponse> roster, IReadOnlyCollection<string>? requestedUsernames)
    {
        if (requestedUsernames is null) return roster;
        var requested = requestedUsernames.Select(item => item.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (requested.Count == 0) throw new ArgumentException("En az bir koordinatör seçmelisiniz.");
        var known = roster.Select(item => item.Username).ToHashSet(StringComparer.Ordinal);
        if (requested.Any(item => !known.Contains(item))) throw new ArgumentException("Seçilen kişilerden biri bu bölümün katalog koordinatörleri arasında yok.");
        return roster.Where(item => requested.Contains(item.Username)).ToList();
    }

    private static User CreateUser(MissingCoordinatorResponse coordinator, Guid departmentId, bool mustChangePassword)
    {
        var words = coordinator.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var firstName = words.Length > 1 ? string.Join(' ', words[..^1]) : coordinator.DisplayName;
        var lastName = words.Length > 1 ? words[^1] : string.Empty;
        return new User
        {
            Id = Guid.NewGuid(),
            Username = coordinator.Username,
            FirstName = Truncate(firstName, NamePartLength),
            LastName = Truncate(lastName, NamePartLength),
            DisplayName = Truncate(coordinator.DisplayName, DisplayNameLength),
            DepartmentId = departmentId,
            MustChangePassword = mustChangePassword,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static int Link(IReadOnlyCollection<CatalogCourse> courses, MissingCoordinatorResponse coordinator, Guid userId)
    {
        var codes = coordinator.CourseCodes.ToHashSet(StringComparer.Ordinal);
        var targets = courses.Where(item => codes.Contains(item.Code) && item.CoordinatorUserId != userId).ToList();
        foreach (var course in targets)
        {
            course.CoordinatorUserId = userId;
            course.CoordinatorUsername = coordinator.Username;
            course.UpdatedAt = DateTime.UtcNow;
        }
        return targets.Count;
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
