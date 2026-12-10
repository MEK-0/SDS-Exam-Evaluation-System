// İstek sahibinin kimlik ve rol bilgisini uygulama katmanına taşır.
namespace SDS.Application.Security;

public sealed record CurrentUser(Guid? Id, string? Role, IReadOnlyCollection<string>? RoleClaims = null)
{
    public bool IsAuthenticated => Id.HasValue;
    public IReadOnlyCollection<string> Roles => RoleClaims ?? FromLegacyRole(Role);
    public bool IsDean => Roles.Contains(RoleNames.Dean);
    public bool IsDepartmentHead => Roles.Contains(RoleNames.DepartmentHead);
    public bool IsSystemAdmin => Roles.Contains(RoleNames.SystemAdmin);
    public bool IsStaffAnywhere => Roles.Contains(RoleNames.Instructor);
    public bool IsAdministrator => IsDean || IsDepartmentHead;

    private static IReadOnlyCollection<string> FromLegacyRole(string? role) => role switch
    {
        RoleNames.SystemAdmin => [RoleNames.SystemAdmin],
        RoleNames.Admin => [RoleNames.Dean],
        RoleNames.AdminInstructor => [RoleNames.Dean, RoleNames.Instructor],
        RoleNames.Instructor => [RoleNames.Instructor],
        _ => []
    };
}

public interface ICurrentUser
{
    CurrentUser Get();
}
