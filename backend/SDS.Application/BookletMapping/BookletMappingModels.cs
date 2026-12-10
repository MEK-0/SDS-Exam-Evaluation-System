// Kitapçık eşleme önerisi, onay/ret istekleri, yanıt modelleri ve servis arayüzlerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.LearningOutcomes;

namespace SDS.Application.BookletMapping;

public sealed record BookletMappingSuggestionResponse(
    string BookletCode,
    string ReferenceBookletCode,
    int ReferenceQuestionNumber,
    int BookletQuestionNumber,
    string? ChoiceMap,
    string Source,
    decimal Confidence);

public sealed record BookletQuestionTextResponse(string BookletCode, int QuestionNumber, string Text);

public sealed record BookletSuggestionSummary(string BookletCode, int QuestionCount, int TextMatched, int AiMatched, int Unmatched, string Message);

public sealed class ApproveBookletSuggestionItem
{
    [Required, StringLength(16, MinimumLength = 1)]
    public string BookletCode { get; set; } = string.Empty;

    public int ReferenceQuestionNumber { get; set; }
    public int BookletQuestionNumber { get; set; }

    [StringLength(32)]
    public string? ChoiceMap { get; set; }
}

public sealed class ApproveBookletSuggestionsRequest
{
    [Required]
    public List<ApproveBookletSuggestionItem> Items { get; set; } = [];
}

public sealed class RejectBookletSuggestionsRequest
{
    [Required, StringLength(16, MinimumLength = 1)]
    public string BookletCode { get; set; } = string.Empty;

    public List<int> BookletQuestionNumbers { get; set; } = [];
}

public interface IBookletMappingSuggestionService
{
    Task<LearningOutcomePageResponse?> GetPageAsync(Guid examId, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> SuggestAsync(Guid examId, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> ApproveAsync(Guid examId, ApproveBookletSuggestionsRequest request, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> RejectAsync(Guid examId, RejectBookletSuggestionsRequest request, CancellationToken cancellationToken);
}

public interface IBookletMappingSuggestionGenerator
{
    Task<IReadOnlyList<BookletSuggestionSummary>> GenerateAsync(Guid examId, string? onlyBookletCode, CancellationToken cancellationToken);
}
