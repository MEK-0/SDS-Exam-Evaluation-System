// Gemini adaptörünün istek biçimini, anahtar güvenliğini, zaman aşımı/tekrar davranışını ve hata eşlemesini sahte HTTP işleyicisiyle doğrular; gerçek çağrı yapılmaz.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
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

    private static HttpResponseMessage Ok(string text)
    {
        var payload = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text } } } } } });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }

    private static GeminiSettings Settings(string model = "gemini-flash-latest", int timeoutMs = 2000, int retries = 1)
    {
        return new GeminiSettings("Gemini", Key, model, TimeSpan.FromMilliseconds(timeoutMs), TimeSpan.FromMilliseconds(timeoutMs * 2), retries);
    }

    private static (GeminiAiClient Client, StubHandler Handler) Create(Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> respond, GeminiSettings? settings = null)
    {
        var handler = new StubHandler(respond);
        return (new GeminiAiClient(new HttpClient(handler), settings ?? Settings()), handler);
    }

    private static AiJsonRequest Request(AiAttachment? attachment = null) => new("Sistem", "Soru metni", Schema, attachment);

    [Fact]
    public async Task IP10_RequestUsesModelHeaderKeyAndStructuredJsonFormat()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Ok("{\"x\":\"y\"}")), Settings("gemini-test-model"));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"y\"}", text);
        var call = Assert.Single(handler.Calls);
        Assert.Contains("models/gemini-test-model:generateContent", call.Uri!.AbsoluteUri);
        Assert.DoesNotContain(Key, call.Uri.AbsoluteUri);
        Assert.Equal(Key, call.Key);
        using var body = JsonDocument.Parse(call.Body);
        var format = body.RootElement.GetProperty("generationConfig").GetProperty("responseFormat").GetProperty("text");
        Assert.Equal("APPLICATION_JSON", format.GetProperty("mimeType").GetString());
        Assert.Equal("object", format.GetProperty("schema").GetProperty("type").GetString());
        Assert.Equal("Sistem", body.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.DoesNotContain(Key, call.Body);
    }

    [Fact]
    public async Task IP10_PdfAttachmentIsSentInline()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(Ok("{}")));

        await client.GenerateJsonAsync(Request(new AiAttachment([1, 2, 3], "application/pdf")), default);

        using var body = JsonDocument.Parse(Assert.Single(handler.Calls).Body);
        var inline = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[1].GetProperty("inline_data");
        Assert.Equal("application/pdf", inline.GetProperty("mime_type").GetString());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), inline.GetProperty("data").GetString());
    }

    [Fact]
    public async Task IP10_QuotaResponseIsMappedAndNotRetried()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.QuotaExceeded, failure.Failure);
        Assert.Equal(AiMessages.Quota, failure.Message);
        Assert.Single(handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task IP10_ClientErrorsAreRejectedWithoutRetry(HttpStatusCode status)
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(status)));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Rejected, failure.Failure);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task IP10_ServerErrorIsRetriedOnceAndThenReported()
    {
        var (client, handler) = Create((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        var failure = await Assert.ThrowsAsync<AiClientException>(() => client.GenerateJsonAsync(Request(), default));

        Assert.Equal(AiFailure.Unavailable, failure.Failure);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task IP10_TransientFailureSucceedsOnRetry()
    {
        var (client, handler) = Create((_, attempt, _) => Task.FromResult(attempt == 1 ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Ok("{\"x\":\"tamam\"}")));

        var text = await client.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"x\":\"tamam\"}", text);
        Assert.Equal(2, handler.Calls.Count);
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
        Assert.Equal("gemini-flash-latest", settings.Model);
        Assert.Equal(TimeSpan.FromSeconds(30), settings.TextTimeout);
        Assert.Equal(TimeSpan.FromSeconds(60), settings.PdfTimeout);
        Assert.Equal(1, settings.Retries);
    }

    [Fact]
    public void IP10_ModelCanBeOverriddenAndDisabledClientIsNotConfigured()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Gemini:Model"] = " gemini-ozel " }).Build();
        var settings = GeminiSettings.From(configuration);

        Assert.Equal("gemini-ozel", settings.Model);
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
