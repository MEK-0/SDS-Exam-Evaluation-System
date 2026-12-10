// Dönem değerlendirme ve iyileştirme önerileri metninin durum modelini ve servis arayüzünü tanımlar; metin, taslak ve kayıt modelleri sınav tarafıyla ortaktır.
namespace SDS.Application.ExamCommentary;

public sealed record TermCommentaryStateResponse(
    bool CanEdit,
    bool IsFrozen,
    bool AiConfigured,
    string? AiModel,
    string? AiMessage,
    CommentaryResponse? Saved);

public interface ITermCommentaryService
{
    Task<TermCommentaryStateResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken);

    Task<CommentaryDraftResponse?> DraftAsync(Guid courseId, CancellationToken cancellationToken);

    Task<CommentaryResponse?> SaveAsync(Guid courseId, SaveCommentaryRequest request, CancellationToken cancellationToken);
}
