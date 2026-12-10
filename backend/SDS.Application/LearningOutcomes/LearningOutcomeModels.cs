// Öğrenme çıktısı ve sınav ilişkilendirme API modellerini tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.LearningOutcomes;

public sealed record LearningOutcomeResponse(Guid Id, Guid CourseId, string Description, int DisplayOrder, DateTime UpdatedAt, string Code);
public sealed record BookletQuestionMappingResponse(string ReferenceBookletCode, string BookletCode, IReadOnlyCollection<BookletQuestionMappingItem> Items);
public sealed record BookletQuestionMappingItem(int ReferenceQuestionNumber, int BookletQuestionNumber, string? ChoiceMap = null);
public sealed record QuestionShareResponse(int QuestionNumber, decimal SharePercent);
public sealed record LearningOutcomeQuestionMapResponse(Guid LearningOutcomeId, IReadOnlyCollection<int> QuestionNumbers, IReadOnlyCollection<QuestionShareResponse> Shares);
public sealed record LearningOutcomePageResponse(IReadOnlyCollection<LearningOutcomeResponse> Outcomes, IReadOnlyCollection<BookletQuestionMappingResponse> BookletMappings, IReadOnlyCollection<LearningOutcomeQuestionMapResponse> QuestionMappings, int QuestionCount, bool IsMultipleChoice, bool IsComplete, int OpticalQuestionCount = 0, IReadOnlyCollection<SDS.Application.BookletMapping.BookletMappingSuggestionResponse>? Suggestions = null, IReadOnlyCollection<SDS.Application.BookletMapping.BookletQuestionTextResponse>? QuestionTexts = null, IReadOnlyCollection<string>? Warnings = null, string? SuggestionNote = null);

public sealed class CreateLearningOutcomeRequest
{
    [Required, StringLength(2000, MinimumLength = 1)]
    public string Description { get; set; } = string.Empty;
}

public sealed class SaveBookletQuestionMappingsRequest
{
    public List<BookletMappingInput> Mappings { get; set; } = [];
}

public sealed class BookletMappingInput
{
    public string ReferenceBookletCode { get; set; } = string.Empty;
    public string BookletCode { get; set; } = string.Empty;
    public List<BookletQuestionMappingItem> Items { get; set; } = [];
}

public sealed class SaveLearningOutcomeMappingsRequest
{
    public List<LearningOutcomeQuestionMapInput> Mappings { get; set; } = [];
}

public sealed class LearningOutcomeQuestionMapInput
{
    public Guid LearningOutcomeId { get; set; }
    public List<int> QuestionNumbers { get; set; } = [];
    public List<QuestionShareInput> Shares { get; set; } = [];
}

public sealed class QuestionShareInput
{
    public int QuestionNumber { get; set; }
    public decimal SharePercent { get; set; }
}

public sealed class ReverseBookletMappingRequest
{
    [Required, StringLength(16, MinimumLength = 1)]
    public string BookletCode { get; set; } = string.Empty;
}

public sealed class CompleteExamRequest
{
    public SaveBookletQuestionMappingsRequest BookletMappings { get; set; } = new();
    public SaveLearningOutcomeMappingsRequest LearningOutcomeMappings { get; set; } = new();
}

public interface ILearningOutcomeService
{
    Task<IReadOnlyCollection<LearningOutcomeResponse>?> GetCourseOutcomesAsync(Guid courseId, CancellationToken cancellationToken);
    Task<LearningOutcomeResponse?> CreateOutcomeAsync(Guid courseId, CreateLearningOutcomeRequest request, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> GetExamPageAsync(Guid examId, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> SaveBookletMappingsAsync(Guid examId, SaveBookletQuestionMappingsRequest request, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> ApplyReverseMappingAsync(Guid examId, ReverseBookletMappingRequest request, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> SaveOutcomeMappingsAsync(Guid examId, SaveLearningOutcomeMappingsRequest request, CancellationToken cancellationToken);
    Task<LearningOutcomePageResponse?> CompleteExamAsync(Guid examId, CompleteExamRequest request, CancellationToken cancellationToken);
}
