// Gemini bağlantısının ortam değişkenlerinden okunan ayarlarını (sağlayıcı, anahtar, model, zaman aşımları) tutar.
using Microsoft.Extensions.Configuration;

namespace SDS.Infrastructure.Ai;

public static class GeminiHttp
{
    public static HttpClient Shared { get; } = new() { Timeout = Timeout.InfiniteTimeSpan };
}

public sealed record GeminiSettings(string? Provider, string? ApiKey, string Model, TimeSpan TextTimeout, TimeSpan PdfTimeout, int Retries, string? FallbackModel = null)
{
    public const string DefaultModel = "gemini-2.5-flash";

    public const string DefaultFallbackModel = "gemini-2.5-flash-lite";

    public bool IsEnabled => string.Equals(Provider, "Gemini", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(ApiKey);

    public static GeminiSettings From(IConfiguration configuration)
    {
        var model = configuration["Gemini:Model"];
        var fallback = configuration["Gemini:FallbackModel"];
        return new GeminiSettings(
            configuration["Ai:Provider"],
            configuration["Gemini:ApiKey"],
            string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(60),
            1,
            string.IsNullOrWhiteSpace(fallback) ? DefaultFallbackModel : fallback.Trim());
    }
}
