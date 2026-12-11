// Vekil başlıklarının yalnız özel ağ adreslerinden kabul edildiğini ve 32 MB yükleme sınırını doğrular.
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using SDS.Api.Security;
using Xunit;

namespace SDS.Tests;

public sealed class ProxyConfigurationTests
{
    [Fact]
    public async Task CANLI_ForwardedProtoAndClientIpAreAcceptedFromDockerNetwork()
    {
        var context = await RunAsync("172.18.0.5", "https", "203.0.113.9, 172.18.0.4");

        Assert.Equal("https", context.Request.Scheme);
        Assert.Equal(IPAddress.Parse("203.0.113.9"), context.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task CANLI_ForwardedHeadersFromPublicAddressAreIgnored()
    {
        var context = await RunAsync("198.51.100.20", "https", "203.0.113.9");

        Assert.Equal("http", context.Request.Scheme);
        Assert.Equal(IPAddress.Parse("198.51.100.20"), context.Connection.RemoteIpAddress);
    }

    [Fact]
    public void CANLI_UploadLimitIs32MegabytesAtKestrelAndForm()
    {
        var kestrel = new KestrelServerOptions();
        var form = new FormOptions();

        ProxyConfiguration.ConfigureKestrel(kestrel);
        ProxyConfiguration.ConfigureForm(form);

        Assert.Equal(32L * 1024 * 1024, kestrel.Limits.MaxRequestBodySize);
        Assert.Equal(32L * 1024 * 1024, form.MultipartBodyLengthLimit);
    }

    private static async Task<HttpContext> RunAsync(string remote, string proto, string forwardedFor)
    {
        var options = new ForwardedHeadersOptions();
        ProxyConfiguration.ConfigureForwardedHeaders(options);
        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            Options.Create(options));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-Proto"] = proto;
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        await middleware.Invoke(context);
        return context;
    }
}
