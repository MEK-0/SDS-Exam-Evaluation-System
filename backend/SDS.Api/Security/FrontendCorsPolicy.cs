// Arayüz kaynağına uygulanan CORS politikasını ve tarayıcıya açılan yanıt başlıklarını tanımlar.
using Microsoft.AspNetCore.Cors.Infrastructure;

namespace SDS.Api.Security;

public static class FrontendCorsPolicy
{
    public const string Name = "Frontend";

    public static void Configure(CorsPolicyBuilder policy)
    {
        policy.WithOrigins("http://localhost:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Content-Disposition");
    }
}
