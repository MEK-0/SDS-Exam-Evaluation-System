// Docker ağındaki vekillerden gelen yönlendirme başlıklarına güvenir ve istek gövdesi sınırını 32 MB yapar.
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Http.Features;

namespace SDS.Api.Security;

public static class ProxyConfiguration
{
    public const long MaximumRequestBodyBytes = 32L * 1024 * 1024;
    private const int ProxyCount = 2;

    public static void ConfigureForwardedHeaders(ForwardedHeadersOptions options)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = ProxyCount;
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("192.168.0.0"), 16));
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.IPv6Loopback, 128));
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("fc00::"), 7));
    }

    public static void ConfigureKestrel(KestrelServerOptions options)
    {
        options.Limits.MaxRequestBodySize = MaximumRequestBodyBytes;
    }

    public static void ConfigureForm(FormOptions options)
    {
        options.MultipartBodyLengthLimit = MaximumRequestBodyBytes;
    }
}
