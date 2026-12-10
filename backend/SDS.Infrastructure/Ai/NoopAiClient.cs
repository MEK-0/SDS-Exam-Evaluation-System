// Yapay zekâ yapılandırılmadığında özelliği kapalı tutan istemcidir; her çağrıda anlaşılır bir hata verir.
using SDS.Application.AiSuggestions;

namespace SDS.Infrastructure.Ai;

public sealed class NoopAiClient(string modelName) : IAiClient
{
    public bool IsConfigured => false;

    public string ModelName { get; } = modelName;

    public Task<string> GenerateJsonAsync(AiJsonRequest request, CancellationToken cancellationToken)
    {
        throw new AiClientException(AiFailure.NotConfigured, AiMessages.NotConfigured);
    }
}
