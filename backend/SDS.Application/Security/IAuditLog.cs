// Yetkili işlemlerin denetim kaydını çağıran servisin işlemine ekler.
namespace SDS.Application.Security;

public interface IAuditLog
{
    Task WriteAsync(
        string action,
        string targetType,
        Guid? targetId,
        string? oldValue,
        string? newValue,
        string? reason,
        CancellationToken cancellationToken);
}

public static class AuditActions
{
    public const string AssistantAssigned = "CourseAssistantAssigned";
    public const string AssistantRemoved = "CourseAssistantRemoved";
    public const string ResponsibleAssigned = "CourseResponsibleAssigned";
    public const string ResponsibleRemoved = "CourseResponsibleRemoved";
    public const string DeanGranted = "DeanGranted";
    public const string DeanRevoked = "DeanRevoked";
    public const string DepartmentHeadAssigned = "DepartmentHeadAssigned";
    public const string DepartmentHeadRemoved = "DepartmentHeadRemoved";
    public const string TermStatusChanged = "TermStatusChanged";
}
