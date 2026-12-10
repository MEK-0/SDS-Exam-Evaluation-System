// Yapay zekâ istemcisi ve öğrenme çıktısı önerisi için arayüzleri, istek/yanıt modellerini ve hata türlerini tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.AiSuggestions;

public enum AiFailure
{
    NotConfigured,
    QuotaExceeded,
    Timeout,
    Rejected,
    Unavailable,
    InvalidResponse
}

public sealed class AiClientException(AiFailure failure, string message) : Exception(message)
{
    public AiFailure Failure { get; } = failure;
}

public sealed record AiAttachment(byte[] Content, string MimeType);

public sealed record AiJsonRequest(string SystemInstruction, string Prompt, string JsonSchema, AiAttachment? Attachment = null, IReadOnlyList<AiAttachment>? ExtraAttachments = null);

public interface IAiClient
{
    bool IsConfigured { get; }

    string ModelName { get; }

    Task<string> GenerateJsonAsync(AiJsonRequest request, CancellationToken cancellationToken);
}

public sealed record OutcomeSuggestion(int QuestionNumber, IReadOnlyList<string> OutcomeCodes, decimal Confidence, string Reason);

public sealed record OutcomeSuggestionStatusResponse(bool IsConfigured, string? Model, bool HasQuestionPaper, string? Message);

public sealed record OutcomeSuggestionResponse(string Model, IReadOnlyList<OutcomeSuggestion> Suggestions, int UnmatchedQuestionCount, string? Warning);

public sealed class AcceptedSuggestionsRequest
{
    [Range(0, 1000)]
    public int AcceptedCount { get; set; }

    [Range(0, 1000)]
    public int ChangedCount { get; set; }
}

public interface IOutcomeSuggestionService
{
    Task<OutcomeSuggestionStatusResponse?> GetStatusAsync(Guid examId, CancellationToken cancellationToken);

    Task<OutcomeSuggestionResponse?> SuggestAsync(Guid examId, CancellationToken cancellationToken);

    Task<bool> RecordAcceptedAsync(Guid examId, AcceptedSuggestionsRequest request, CancellationToken cancellationToken);
}

public static class AiMessages
{
    public const string NotConfigured = "Yapay zekâ yapılandırılmamış. Yönetici ortam değişkenlerine Gemini anahtarını eklemelidir; eşleştirmeyi elle yapabilirsiniz.";
    public const string Quota = "Yapay zekâ kullanım kotası doldu. Bir süre sonra tekrar deneyin ya da eşleştirmeyi elle yapın.";
    public const string Timeout = "Yapay zekâ zamanında yanıt vermedi. Lütfen tekrar deneyin.";
    public const string Rejected = "Yapay zekâ servisi isteği reddetti. API anahtarını ve model adını kontrol edin.";
    public const string Busy = "Yapay zekâ servisi şu an yoğun, biraz sonra tekrar deneyin.";
    public const string InvalidKey = "Yapay zekâ anahtarı geçersiz.";
    public const string ModelNotFound = "Yapay zekâ modeli bulunamadı (Gemini__Model).";
    public const string Unavailable = "Yapay zekâ servisine şu anda ulaşılamıyor. Daha sonra tekrar deneyin.";
    public const string InvalidResponse = "Yapay zekâ geçerli bir öneri üretemedi. Tekrar deneyin ya da eşleştirmeyi elle yapın.";
}
