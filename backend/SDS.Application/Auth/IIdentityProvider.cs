// Kimlik doğrulama sağlayıcısı sözleşmesi: yalnızca "kullanıcı kim?" sorusunu yanıtlar; rol ve kapsam atama kayıtlarından gelir.
namespace SDS.Application.Auth;

public interface IIdentityProvider
{
    Task<AuthenticatedIdentity?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}

public sealed record AuthenticatedIdentity(Guid UserId);
