// HTTP isteğindeki JWT claim bilgilerini uygulama kimliğine dönüştürür.
using System.Security.Claims;
using SDS.Application.Security;

namespace SDS.Api.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public CurrentUser Get()
    {
        var principal = httpContextAccessor.HttpContext?.User;
        var idValue = principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal?.FindFirstValue("sub");
        if (!Guid.TryParse(idValue, out var id)) return new CurrentUser(null, null);
        var roles = principal?.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Distinct().ToList() ?? [];
        return new CurrentUser(id, RoleNames.DeriveLegacyRole(roles), roles);
    }
}
