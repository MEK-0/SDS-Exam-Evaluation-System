// Yerel kullanıcı adı ve parola ile kimlik doğrular; kullanıcı adı büyük/küçük harf duyarsızdır.
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Auth;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class LocalPasswordIdentityProvider(SdsDbContext dbContext) : IIdentityProvider
{
    private readonly PasswordHasher<User> passwordHasher = new();

    public async Task<AuthenticatedIdentity?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken)
    {
        var normalized = username.Trim().ToLowerInvariant();
        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Username == normalized && item.AuthSource == AuthSource.Local, cancellationToken);
        if (user is null || !user.IsActive) return null;
        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed) return null;
        return new AuthenticatedIdentity(user.Id);
    }
}
