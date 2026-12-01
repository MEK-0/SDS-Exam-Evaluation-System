// Pasif kullanıcı oturumunu reddeder ve geçici parola kullanan kullanıcılara zorunlu şifre değişikliğini uygular.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Infrastructure.Persistence;

namespace SDS.Api.Middleware;

public sealed class PasswordChangeRequiredMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SdsDbContext dbContext, ICurrentUser currentUser)
    {
        if (context.User.Identity?.IsAuthenticated == true && context.Request.Path.StartsWithSegments("/api"))
        {
            var userId = currentUser.Get().Id;
            var state = userId.HasValue
                ? await dbContext.Users
                    .AsNoTracking()
                    .Where(item => item.Id == userId.Value)
                    .Select(item => new { item.IsActive, item.MustChangePassword })
                    .SingleOrDefaultAsync(context.RequestAborted)
                : null;
            if (userId.HasValue && (state is null || !state.IsActive))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { success = false, data = (object?)null, message = "Hesabınız pasif ya da bulunamadı. Lütfen yeniden giriş yapın veya yöneticinizle iletişime geçin.", errors = Array.Empty<string>() }, context.RequestAborted);
                return;
            }

            var passwordChangeExempt = context.Request.Path.StartsWithSegments("/api/auth/change-password") || context.Request.Path.StartsWithSegments("/api/auth/me");
            if (state is { MustChangePassword: true } && !passwordChangeExempt)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { success = false, data = (object?)null, message = "Devam etmek için önce şifrenizi değiştirmeniz gerekir.", errors = Array.Empty<string>() }, context.RequestAborted);
                return;
            }
        }
        await next(context);
    }
}
