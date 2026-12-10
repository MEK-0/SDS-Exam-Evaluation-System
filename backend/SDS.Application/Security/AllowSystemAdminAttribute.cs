// Sistem Yöneticisinin erişebileceği (akademik olmayan) controller veya uç noktaları işaretler.
namespace SDS.Application.Security;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowSystemAdminAttribute : Attribute;
