// SDS rollerini ve yetki gruplarını tek bir yerde tanımlar.
namespace SDS.Application.Security;

public static class RoleNames
{
    public const string Dean = "Dean";
    public const string DepartmentHead = "DepartmentHead";
    public const string Instructor = "Instructor";
    public const string SystemAdmin = "SystemAdmin";
    public const string Management = Dean + "," + DepartmentHead;
    public const string Admin = "Admin";
    public const string AdminInstructor = "AdminInstructor";

    public static string DeriveLegacyRole(IEnumerable<string> roles)
    {
        var list = roles.ToList();
        if (list.Contains(SystemAdmin)) return SystemAdmin;
        var isManagement = list.Contains(Dean) || list.Contains(DepartmentHead);
        var isStaff = list.Contains(Instructor);
        if (isManagement && isStaff) return AdminInstructor;
        return isManagement ? Admin : Instructor;
    }
}
