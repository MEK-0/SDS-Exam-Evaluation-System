// Gemini adaptörünün istek biçimini, anahtar güvenliğini, zaman aşımı/tekrar/yedek model davranışını, yanıt ayrıştırmasını ve hata eşlemesini sahte HTTP işleyicisiyle doğrular; gerçek çağrı yapılmaz.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SDS.Application.AiSuggestions;
using SDS.Infrastructure.Ai;
using Xunit;

namespace SDS.Tests;

public sealed class GeminiAiClientTests
{
    private const string Key = "sahte-anahtar-123";
    private const string Schema = "{\"type\":\"object\",\"properties\":{\"x\":{\"type\":\"string\"}}}";

    private sealed class StubHandler(Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(Uri? Uri, string? Key, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var key = request.Headers.TryGetValues("x-goog-api-key", out var values) ? string.Join(",", values) : null;
            Calls.Add((request.RequestUri, key, body));
            return await respond(request, Calls.Count, cancellationToken);
        }
    }

    private sealed class ListLogger : ILogger<GeminiAiClient>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private static HttpResponseMessage Ok(string text)
    {
        var payload = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text } } } } } });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string errorStatus, string message, string? reason = null)
    {
        var details = reason is null ? Array.Empty<object>() : [new { reason }];
        var payload = JsonSerializer.Serialize(new { error = new { code = (int)status, message, status = errorStatus, details } });
        return new HttpResponseMessage(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }

    private static GeminiSettings Settings(string model = "gemini-2.5-flash", int timeoutMs = 2000, int retries = 1, string? fallback = null)
    {
        return new GeminiSettings("Gemini", Key, model, TimeSpan.FromMilliseconds(timeoutMs), TimeSpan.FromMilliseconds(timeoutMs * 2), retries, fallback);
    }

    private static (GeminiAiClient Client, StubHandler Handler) Create(
        Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> respond,
        GeminiSettings? settings = null,
        ILogger<GeminiAiClient>? logger = null)
    {
        var handler = new StubHandler(respond);
        return (new GeminiAiClient(new HttpClient(handler), settings ?? Settings(), logger), handler);
    }

    private static AiJsonRequest Request(AiAttachment? attachment = null) => new("Sistem", "Soru metni", Schema, attachment);

    [Fact]
    public async Task IP10_RequestUsesModelHeaderKeyAndClassicStructuredJsonFields()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Ok("{\"x\":\"y\"}")), Settings("gemini-test-model"));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"y\"}", text);
        var call = Assert.Single(handler.Calls);
        Assert.Contains("models/gemini-test-model:generateContent", call.Uri!.AbsoluteUri);
        Assert.DoesNotContain(Key, call.Uri.AbsoluteUri);
        Assert.Equal(Key, call.Key);
        using var body = JsonDocument.Parse(call.Body);
        var config = body.RootElement.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.Equal("object", config.GetProperty("responseJsonSchema").GetProperty("type").GetString());
        Assert.Equal(0, config.GetProperty("temperature").GetDouble());
        Assert.False(config.TryGetProperty("responseFormat", out _));
        Assert.DoesNotContain("responseFormat", call.Body);
        Assert.Equal("Sistem", body.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.DoesNotContain(Key, call.Body);
    }

    [Fact]
    public async Task IP10_PdfAttachmentIsSentAsInlineDataInParts()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Ok("{}")));

        await client.GenerateJsonAsync(Request(new AiAttachment([1, 2, 3], "application/pdf")), default);

        using var body = JsonDocument.Parse(Assert.Single(handler.Calls).Body);
        var inline = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[1].GetProperty("inlineData");
        Assert.Equal("application/pdf", inline.GetProperty("mimeType").GetString());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), inline.GetProperty("data").GetString());
    }

    [Fact]
    public async Task IP10_ThoughtPartsAreSkippedAndExtraFieldsDoNotBreakParsing()
    {
        var payload = """
            {"candidates":[{"content":{"role":"model","parts":[
              {"text":"düşünce metni","thought":true},
              {"thoughtSignature":"abc","functionCall":null},
              {"text":"{\"x\":\"gercek\"}","thoughtSignature":"imza"}
            ]},"finishReason":"STOP"}],"usageMetadata":{"thoughtsTokenCount":12}}
            """;
        var (client, _) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) }));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"gercek\"}", text);
    }

    [Fact]
    public async Task IP10_ResponseWithOnlyThoughtPartsIsInvalid()
    {
        var payload = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"dusunce\",\"thought\":true}]}}]}";
        var (client, _) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) }));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.InvalidResponse, failure.Failure);
    }

    [Fact]
    public async Task IP10_ServiceUnavailableRetriesOnceWithFallbackModel()
    {
        var (client, handler) = Create(
            (_, attempt, _) => Task.FromResult(attempt == 1 ? Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "high demand") : Ok("{\"x\":\"yedek\"}")),
            Settings("gemini-2.5-flash", fallback: "gemini-2.5-flash-lite"));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"yedek\"}", text);
        Assert.Equal(2, handler.Calls.Count);
        Assert.Contains("models/gemini-2.5-flash:generateContent", handler.Calls[0].Uri!.AbsoluteUri);
        Assert.Contains("models/gemini-2.5-flash-lite:generateContent", handler.Calls[1].Uri!.AbsoluteUri);
    }

    [Fact]
    public async Task IP10_ServiceUnavailableOnFallbackToo_ReportsBusyWithoutFurtherCalls()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "high demand")), Settings(fallback: "gemini-2.5-flash-lite"));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Unavailable, failure.Failure);
        Assert.Equal(AiMessages.Busy, failure.Message);
        Assert.Equal("Yapay zekâ servisi şu an yoğun, biraz sonra tekrar deneyin.", failure.Message);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task IP10_ServiceUnavailableWithoutFallbackIsRetriedOnSameModel()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "high demand")));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiMessages.Busy, failure.Message);
        Assert.Equal(2, handler.Calls.Count);
        Assert.All(handler.Calls, call => Assert.Contains("models/gemini-2.5-flash:generateContent", call.Uri!.AbsoluteUri));
    }

    [Fact]
    public async Task IP10_FallbackEqualToPrimaryIsNotUsedAsFallback()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "x")), Settings(fallback: "gemini-2.5-flash"));

        await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task IP10_QuotaResponseIsMappedAndNotRetried()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(HttpStatusCode.TooManyRequests, "RESOURCE_EXHAUSTED", "quota")), Settings(fallback: "gemini-2.5-flash-lite"));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.QuotaExceeded, failure.Failure);
        Assert.Equal(AiMessages.Quota, failure.Message);
        Assert.Single(handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", "API_KEY_INVALID", "Yapay zekâ anahtarı geçersiz.")]
    [InlineData(HttpStatusCode.Forbidden, "PERMISSION_DENIED", "API_KEY_INVALID", "Yapay zekâ anahtarı geçersiz.")]
    [InlineData(HttpStatusCode.NotFound, "NOT_FOUND", null, "Yapay zekâ modeli bulunamadı (Gemini__Model).")]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", null, "Yapay zekâ servisi isteği reddetti. API anahtarını ve model adını kontrol edin.")]
    [InlineData(HttpStatusCode.Forbidden, "PERMISSION_DENIED", null, "Yapay zekâ servisi isteği reddetti. API anahtarını ve model adını kontrol edin.")]
    public async Task IP10_ClientErrorsMapToSpecificMessagesWithoutRetry(HttpStatusCode status, string errorStatus, string? reason, string expected)
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(status, errorStatus, "hata", reason)), Settings(fallback: "gemini-2.5-flash-lite"));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Rejected, failure.Failure);
        Assert.Equal(expected, failure.Message);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task IP10_OtherServerErrorsAreRetriedOnceOnSameModelAndReported()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Error(HttpStatusCode.InternalServerError, "INTERNAL", "oops")), Settings(fallback: "gemini-2.5-flash-lite"));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Unavailable, failure.Failure);
        Assert.Equal(AiMessages.Unavailable, failure.Message);
        Assert.Equal(2, handler.Calls.Count);
        Assert.All(handler.Calls, call => Assert.Contains("models/gemini-2.5-flash:generateContent", call.Uri!.AbsoluteUri));
    }

    [Fact]
    public async Task IP10_TransientFailureSucceedsOnRetry()
    {
        var (client, handler) = Create((_, attempt, _) => Task.FromResult(attempt == 1 ? Error(HttpStatusCode.BadGateway, "UNAVAILABLE", "gecici") : Ok("{\"x\":\"tamam\"}")));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"tamam\"}", text);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task IP10_FailureLogsHttpCodeStatusAndMessageButNoPromptBodyOrKey()
    {
        var logger = new ListLogger();
        var (client, _) = Create(
            (_, _, _) => Task.FromResult(Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "This model is currently experiencing high demand.")),
            Settings(fallback: null),
            logger);

        await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(new AiAttachment([9, 9], "application/pdf")), default));

        var warnings = logger.Entries.Where(item => item.Level == LogLevel.Warning).Select(item => item.Text).ToList();
        Assert.NotEmpty(warnings);
        Assert.All(warnings, text =>
        {
            Assert.Contains("Http=503", text);
            Assert.Contains("Durum=UNAVAILABLE", text);
            Assert.Contains("high demand", text);
            Assert.DoesNotContain(Key, text);
            Assert.DoesNotContain("Soru metni", text);
            Assert.DoesNotContain("Sistem", text);
            Assert.DoesNotContain(Convert.ToBase64String([9, 9]), text);
        });
        Assert.DoesNotContain(logger.Entries, item => item.Text.Contains(Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task IP10_SlowResponseTimesOutAndIsRetriedOnce()
    {
        var (client, handler) = Create(async (_, _, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);
            return Ok("{}");
        }, Settings(timeoutMs: 80));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Timeout, failure.Failure);
        Assert.Equal(AiMessages.Timeout, failure.Message);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task IP10_PdfRequestsGetLongerTimeoutThanTextRequests()
    {
        var settings = new GeminiSettings("Gemini", Key, "m", TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(600), 0);
        var (client, _) = Create(async (_, _, token) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), token);
            return Ok("{\"x\":\"1\"}");
        }, settings);

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));
        var text = await client.GenerateJsonAsync(Request(new AiAttachment([1], "application/pdf")), default);

        Assert.Equal(AiFailure.Timeout, failure.Failure);
        Assert.Equal("{\"x\":\"1\"}", text);
    }

    [Fact]
    public async Task IP10_UnparseableBodyIsInvalidResponse()
    {
        var (client, _) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"candidates\":[]}") }));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.InvalidResponse, failure.Failure);
    }

    [Fact]
    public async Task IP10_CallerCancellationIsNotReportedAsTimeout()
    {
        var (client, _) = Create(async (_, _, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);
            return Ok("{}");
        });
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GenerateJsonAsync(Request(), source.Token));
    }

    [Theory]
    [InlineData("Gemini", "anahtar", true)]
    [InlineData("gemini", "anahtar", true)]
    [InlineData("Gemini", "", false)]
    [InlineData("Gemini", null, false)]
    [InlineData(null, "anahtar", false)]
    [InlineData("Baska", "anahtar", false)]
    public void IP10_SettingsEnableOnlyWithProviderAndKey(string? provider, string? key, bool enabled)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:Provider"] = provider, ["Gemini:ApiKey"] = key }).Build();

        var settings = GeminiSettings.From(configuration);

        Assert.Equal(enabled, settings.IsEnabled);
        Assert.Equal("gemini-2.5-flash", settings.Model);
        Assert.Equal("gemini-2.5-flash-lite", settings.FallbackModel);
        Assert.Equal(TimeSpan.FromSeconds(30), settings.TextTimeout);
        Assert.Equal(TimeSpan.FromSeconds(60), settings.PdfTimeout);
        Assert.Equal(1, settings.Retries);
    }

    [Fact]
    public void IP10_ModelAndFallbackCanBeOverriddenAndDisabledClientIsNotConfigured()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:Model"] = " gemini-ozel ",
            ["Gemini:FallbackModel"] = " gemini-yedek "
        }).Build();
        var settings = GeminiSettings.From(configuration);

        Assert.Equal("gemini-ozel", settings.Model);
        Assert.Equal("gemini-yedek", settings.FallbackModel);
        Assert.False(new GeminiAiClient(new HttpClient(), settings).IsConfigured);
        Assert.False(new NoopAiClient(settings.Model).IsConfigured);
    }

    [Fact]
    public async Task IP10_DisabledClientThrowsNotConfiguredWithoutNetworkCall()
    {
        var handler = new StubHandler((_, _, _) => Task.FromResult(Ok("{}")));
        var client = new GeminiAiClient(new HttpClient(handler), new GeminiSettings("Gemini", null, "m", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), 1));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.NotConfigured, failure.Failure);
        Assert.Empty(handler.Calls);
    }
}
