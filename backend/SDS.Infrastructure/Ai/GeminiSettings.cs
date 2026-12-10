// Gemini bağlantısının ortam değişkenlerinden okunan ayarlarını (sağlayıcı, anahtar, model, zaman aşımları) tutar.
using Microsoft.Extensions.Configuration;

namespace SDS.Infrastructure.Ai;

public static class GeminiHttp
{
    public static HttpClient Shared { get; } = new() { Timeout = Timeout.InfiniteTimeSpan };
}

public sealed record GeminiSettings(string? Provider, string? ApiKey, string Model, TimeSpan TextTimeout, TimeSpan PdfTimeout, int Retries)
{
    public const string DefaultModel = "gemini-flash-latest";

    public bool IsEnabled => string.Equals(Provider, "Gemini", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(ApiKey);

    public static GeminiSettings From(IConfiguration configuration)
    {
        var model = configuration["Gemini:Model"];
        return new GeminiSettings(
            configuration["Ai:Provider"],
            configuration["Gemini:ApiKey"],
            string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(60),
            1);
    }
}
