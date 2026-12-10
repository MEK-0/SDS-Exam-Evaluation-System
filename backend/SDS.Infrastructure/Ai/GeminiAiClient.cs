// Gemini generateContent uç noktasına yapılandırılmış JSON istekleri gönderir; zaman aşımı, tekrar ve hata eşlemesini uygular.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using SDS.Application.AiSuggestions;

namespace SDS.Infrastructure.Ai;

public sealed class GeminiAiClient(HttpClient httpClient, GeminiSettings settings) : IAiClient
{
    private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/";

    public bool IsConfigured => settings.IsEnabled;

    public string ModelName => settings.Model;

    public async Task<string> GenerateJsonAsync(AiJsonRequest request, CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new AiClientException(AiFailure.NotConfigured, AiMessages.NotConfigured);
        var timeout = request.Attachment is null ? settings.TextTimeout : settings.PdfTimeout;
        AiClientException? last = null;
        for (var attempt = 0; attempt <= settings.Retries; attempt++)
        {
            try
            {
                return await SendOnceAsync(request, timeout, cancellationToken);
            }
            catch (AiClientException exception) when (exception.Failure is AiFailure.Timeout or AiFailure.Unavailable)
            {
                last = exception;
            }
        }
        throw last!;
    }

    private async Task<string> SendOnceAsync(AiJsonRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{Endpoint}{Uri.EscapeDataString(settings.Model)}:generateContent")
        {
            Content = JsonContent.Create(BuildBody(request))
        };
        message.Headers.Add("x-goog-api-key", settings.ApiKey);
        try
        {
            using var response = await httpClient.SendAsync(message, linked.Token);
            if (!response.IsSuccessStatusCode) throw MapStatus(response.StatusCode);
            var text = await response.Content.ReadAsStringAsync(linked.Token);
            return ExtractText(text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiClientException(AiFailure.Timeout, AiMessages.Timeout);
        }
        catch (HttpRequestException)
        {
            throw new AiClientException(AiFailure.Unavailable, AiMessages.Unavailable);
        }
    }

    private static JsonObject BuildBody(AiJsonRequest request)
    {
        var parts = new JsonArray { new JsonObject { ["text"] = request.Prompt } };
        if (request.Attachment is not null)
        {
            parts.Add(new JsonObject
            {
                ["inline_data"] = new JsonObject
                {
                    ["mime_type"] = request.Attachment.MimeType,
                    ["data"] = Convert.ToBase64String(request.Attachment.Content)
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
                ["responseFormat"] = new JsonObject
                {
                    ["text"] = new JsonObject
                    {
                        ["mimeType"] = "APPLICATION_JSON",
                        ["schema"] = JsonNode.Parse(request.JsonSchema)
                    }
                }
            }
        };
    }

    private static AiClientException MapStatus(HttpStatusCode status)
    {
        if (status == HttpStatusCode.TooManyRequests) return new AiClientException(AiFailure.QuotaExceeded, AiMessages.Quota);
        if ((int)status >= 500) return new AiClientException(AiFailure.Unavailable, AiMessages.Unavailable);
        return new AiClientException(AiFailure.Rejected, AiMessages.Rejected);
    }

    private static string ExtractText(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var text = document.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString();
            if (string.IsNullOrWhiteSpace(text)) throw new AiClientException(AiFailure.InvalidResponse, AiMessages.InvalidResponse);
            return text;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiClientException(AiFailure.InvalidResponse, AiMessages.InvalidResponse);
        }
    }
}
