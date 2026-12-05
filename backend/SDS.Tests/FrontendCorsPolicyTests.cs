// Rapor dosya adının tarayıcıdan okunabilmesi için CORS politikasını sınar.
using Microsoft.AspNetCore.Cors.Infrastructure;
using SDS.Api.Security;
using Xunit;

namespace SDS.Tests;

public sealed class FrontendCorsPolicyTests
{
    [Fact]
    public void Y5_31_DownloadFileNameHeaderIsExposedToFrontend()
    {
        var builder = new CorsPolicyBuilder();

        FrontendCorsPolicy.Configure(builder);
        var policy = builder.Build();

        Assert.Contains("Content-Disposition", policy.ExposedHeaders);
        Assert.Equal(["http://localhost:5173"], policy.Origins);
    }
}
