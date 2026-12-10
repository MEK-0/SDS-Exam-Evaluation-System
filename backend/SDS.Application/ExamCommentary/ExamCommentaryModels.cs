// Sınav değerlendirme ve iyileştirme önerileri metninin modellerini, taslak deposu ve servis arayüzlerini tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.ExamCommentary;

public sealed record CommentarySuggestion(IReadOnlyList<int> QuestionNumbers, IReadOnlyList<string> OutcomeCodes, decimal? Rate, string Text);

public sealed record ExamCommentaryResponse(
    string Text,
    IReadOnlyList<CommentarySuggestion> Suggestions,
    string Source,
    string? Model,
    string CreatedByName,
    string ApprovedByName,
    DateTime CreatedAt,
    DateTime ApprovedAt);

public sealed record ExamCommentaryStateResponse(
    bool ExamCompleted,
    bool CanEdit,
    bool AiConfigured,
    string? AiModel,
    string? AiMessage,
    ExamCommentaryResponse? Saved);

public sealed record CommentaryDraftResponse(Guid DraftId, string Model, string Text, IReadOnlyList<CommentarySuggestion> Suggestions);

public sealed class SaveCommentaryRequest
{
    [Required(ErrorMessage = "Değerlendirme metni boş bırakılamaz.")]
    [StringLength(8000, ErrorMessage = "Değerlendirme metni en fazla 8000 karakter olabilir.")]
    public string Text { get; set; } = string.Empty;

    public Guid? DraftId { get; set; }
}

public sealed record CommentaryDraftEntry(Guid ScopeId, Guid UserId, string TextHash, string Model, IReadOnlyList<CommentarySuggestion> Suggestions, DateTime ExpiresAt);

public interface ICommentaryDraftStore
{
    Guid Add(CommentaryDraftEntry entry);

    CommentaryDraftEntry? Find(Guid draftId, Guid scopeId, Guid userId);
}

public interface IExamCommentaryService
{
    Task<ExamCommentaryStateResponse?> GetAsync(Guid examId, CancellationToken cancellationToken);

    Task<CommentaryDraftResponse?> DraftAsync(Guid examId, CancellationToken cancellationToken);

    Task<ExamCommentaryResponse?> SaveAsync(Guid examId, SaveCommentaryRequest request, CancellationToken cancellationToken);
}

public static class CommentarySources
{
    public const string Manual = "Manual";
    public const string Ai = "Ai";
    public const string AiEdited = "AiEdited";
}
