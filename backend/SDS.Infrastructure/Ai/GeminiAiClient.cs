// Gemini generateContent uç noktasına yapılandırılmış JSON istekleri gönderir; zaman aşımı, tekrar, yedek model ve hata eşlemesini uygular.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;

namespace SDS.Infrastructure.Ai;

public sealed class GeminiAiClient(HttpClient httpClient, GeminiSettings settings, ILogger<GeminiAiClient>? logger = null) : IAiClient
{
    private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/";
    private const int MaximumLoggedMessageLength = 300;

    public bool IsConfigured => settings.IsEnabled;

    public string ModelName => settings.Model;

    public async Task<string> GenerateJsonAsync(AiJsonRequest request, CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new AiClientException(AiFailure.NotConfigured, AiMessages.NotConfigured);
        var timeout = request.Attachment is null && request.ExtraAttachments is not { Count: > 0 } ? settings.TextTimeout : settings.PdfTimeout;
        var model = settings.Model;
        var fallbackUsed = false;
        var retriesLeft = settings.Retries;
        while (true)
        {
            try
            {
                return await SendOnceAsync(model, request, timeout, cancellationToken);
            }
            catch (GeminiCallException exception)
            {
                if (exception.IsServiceUnavailable && !fallbackUsed && HasFallback())
                {
                    fallbackUsed = true;
                    model = settings.FallbackModel!;
                    continue;
                }
                var retryable = exception.Failure is AiFailure.Timeout or AiFailure.Unavailable && !(exception.IsServiceUnavailable && fallbackUsed);
                if (retryable && retriesLeft > 0)
                {
                    retriesLeft--;
                    continue;
                }
                throw new AiClientException(exception.Failure, exception.Message);
            }
        }
    }

    private bool HasFallback()
    {
        return !string.IsNullOrWhiteSpace(settings.FallbackModel)
            && !string.Equals(settings.FallbackModel, settings.Model, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> SendOnceAsync(string model, AiJsonRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{Endpoint}{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = JsonContent.Create(BuildBody(request))
        };
        message.Headers.Add("x-goog-api-key", settings.ApiKey);
        try
        {
            using var response = await httpClient.SendAsync(message, linked.Token);
            var body = await response.Content.ReadAsStringAsync(linked.Token);
            if (!response.IsSuccessStatusCode) throw MapError(response.StatusCode, body, model);
            return ExtractText(body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger?.LogWarning("Gemini isteği zaman aşımına uğradı: Model={Model}", model);
            throw new GeminiCallException(AiFailure.Timeout, AiMessages.Timeout, false);
        }
        catch (HttpRequestException)
        {
            logger?.LogWarning("Gemini bağlantı hatası: Model={Model}", model);
            throw new GeminiCallException(AiFailure.Unavailable, AiMessages.Unavailable, false);
        }
    }

    private static JsonObject BuildBody(AiJsonRequest request)
    {
        var parts = new JsonArray { new JsonObject { ["text"] = request.Prompt } };
        if (request.Attachment is not null)
        {
            parts.Add(new JsonObject
            {
                ["inlineData"] = new JsonObject
                {
                    ["mimeType"] = request.Attachment.MimeType,
                    ["data"] = Convert.ToBase64String(request.Attachment.Content)
                }
            });
        }
        foreach (var extra in request.ExtraAttachments ?? [])
        {
            parts.Add(new JsonObject
            {
                ["inlineData"] = new JsonObject
                {
                    ["mimeType"] = extra.MimeType,
                    ["data"] = Convert.ToBase64String(extra.Content)
                }
            });
        }
        return new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray { new JsonObject { ["text"] = request.SystemInstruction } } },
            ["contents"] = new JsonArray { new JsonObject { ["role"] = "user", ["parts"] = parts } },
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = 0.2,
                ["responseMimeType"] = "application/json",
                ["responseJsonSchema"] = JsonNode.Parse(request.JsonSchema)
            }
        };
    }

    private GeminiCallException MapError(HttpStatusCode statusCode, string body, string model)
    {
        var detail = ReadError(body);
        logger?.LogWarning(
            "Gemini isteği başarısız: Model={Model}; Http={Http}; Durum={Status}; Mesaj={Message}",
            model,
            (int)statusCode,
            detail.Status,
            detail.Message);
        var keyInvalid = body.Contains("API_KEY_INVALID", StringComparison.Ordinal);
        if (statusCode == HttpStatusCode.TooManyRequests) return new GeminiCallException(AiFailure.QuotaExceeded, AiMessages.Quota, false);
        if (statusCode == HttpStatusCode.ServiceUnavailable) return new GeminiCallException(AiFailure.Unavailable, AiMessages.Busy, true);
        if ((int)statusCode >= 500) return new GeminiCallException(AiFailure.Unavailable, AiMessages.Unavailable, false);
        if (statusCode == HttpStatusCode.NotFound) return new GeminiCallException(AiFailure.Rejected, AiMessages.ModelNotFound, false);
        if (keyInvalid || statusCode == HttpStatusCode.Unauthorized) return new GeminiCallException(AiFailure.Rejected, AiMessages.InvalidKey, false);
        return new GeminiCallException(AiFailure.Rejected, AiMessages.Rejected, false);
    }

    private static (string? Status, string? Message) ReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("error", out var error)) return (null, null);
            var status = error.TryGetProperty("status", out var statusValue) ? statusValue.GetString() : null;
            var text = error.TryGetProperty("message", out var messageValue) ? messageValue.GetString() : null;
            if (text is { Length: > MaximumLoggedMessageLength }) text = text[..MaximumLoggedMessageLength];
            return (status, text);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string ExtractText(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0) throw Invalid();
            if (!candidates[0].TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts)) throw Invalid();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
                if (!part.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String) continue;
                var value = text.GetString();
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            throw Invalid();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw Invalid();
        }
    }

    private static GeminiCallException Invalid() => new(AiFailure.InvalidResponse, AiMessages.InvalidResponse, false);

    private sealed class GeminiCallException(AiFailure failure, string message, bool isServiceUnavailable) : Exception(message)
    {
        public AiFailure Failure { get; } = failure;

        public bool IsServiceUnavailable { get; } = isServiceUnavailable;
    }
}
