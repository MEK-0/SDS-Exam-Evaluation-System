// Testlerde gerçek yapay zekâ servisini çağırmadan gelen istekleri kaydeden ve hazır yanıt ya da hata dönen sahte istemcidir.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SDS.Application.AiSuggestions;

namespace SDS.Tests;

internal sealed class FakeAiClient : IAiClient
{
    public bool IsConfigured { get; set; } = true;

    public string ModelName { get; set; } = "sahte-model";

    public Func<AiJsonRequest, string> Respond { get; set; } = _ => "{\"questions\":[]}";

    public AiClientException? Failure { get; set; }

    public List<AiJsonRequest> Requests { get; } = [];

    public Task<string> GenerateJsonAsync(AiJsonRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Failure is not null) throw Failure;
        return Task.FromResult(Respond(request));
    }
}
