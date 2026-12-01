// Durum değiştiren controller eylemlerinin denetim kaydı yazıp yazmadığını yansıma testinde doğrulamak için işaretler.
namespace SDS.Application.Security;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class AuditedMutationAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class NotAuditedMutationAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
