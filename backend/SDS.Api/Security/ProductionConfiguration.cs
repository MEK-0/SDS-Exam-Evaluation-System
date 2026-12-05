// Geliştirme ortamı dışında açılışta güvenli olmayan yapılandırmayı reddeder.
using SDS.Application.Security;

namespace SDS.Api.Security;

public static class ProductionConfiguration
{
    public static void EnsureSafe(IConfiguration configuration)
    {
        var jwtKey = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || PlaceholderSecrets.IsPlaceholder(jwtKey))
        {
            throw new InvalidOperationException("Jwt:Key boş ya da örnek bir yer tutucu. Rastgele üretilmiş, en az 32 karakterlik bir anahtar tanımlayın (Jwt__Key).");
        }
    }
}
