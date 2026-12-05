// Soru bankasının süzme isteği, yanıt modelleri ve servis sözleşmesini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;

namespace SDS.Application.QuestionBank;

public sealed class QuestionBankQuery
{
    [StringLength(200, ErrorMessage = "Arama metni en fazla 200 karakter olabilir.")]
    public string? Search { get; set; }

    public Guid? CatalogCourseId { get; set; }

    public Guid? OutcomeId { get; set; }

    [Range(1, 5, ErrorMessage = "Güçlük derecesi 1 ile 5 arasında olmalıdır.")]
    public int? DifficultyLevel { get; set; }

    [Range(1, 100000, ErrorMessage = "Sayfa numarası 1 ile 100000 arasında olmalıdır.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Sayfa boyutu 1 ile 100 arasında olmalıdır.")]
    public int PageSize { get; set; } = 20;
}

public sealed record QuestionBankResponse(
    IReadOnlyList<QuestionBankItem> Items,
    int TotalCount,
    int Page,
    int PageSize,
    IReadOnlyList<QuestionBankCourse> Courses,
    IReadOnlyList<QuestionBankOutcome> Outcomes);

public sealed record QuestionBankItem(
    Guid QuestionId,
    Guid CatalogCourseId,
    string CourseCode,
    string CourseName,
    Guid CourseId,
    Guid ExamId,
    string AcademicYear,
    TermSeason Season,
    string TermName,
    ExamType ExamType,
    DateOnly? ExamDate,
    int QuestionNumber,
    string? Text,
    bool HasText,
    IReadOnlyList<ParsedPaperOption> Options,
    decimal Points,
    IReadOnlyList<QuestionBankItemOutcome> Outcomes,
    int? ParticipatingCount,
    decimal? SuccessRate,
    decimal? CorrectRate,
    decimal? Difficulty,
    int? DifficultyLevel,
    decimal? Discrimination,
    string? DiscriminationNote,
    bool IsCancelled,
    IReadOnlyList<string> CancelledBooklets,
    IReadOnlyList<QuestionUsage> History);

public sealed record QuestionBankItemOutcome(Guid OutcomeId, string Code, string Description, int VersionNo, decimal SharePercent);

public sealed record QuestionUsage(
    Guid QuestionId,
    Guid CourseId,
    Guid ExamId,
    string TermName,
    ExamType ExamType,
    DateOnly? ExamDate,
    int QuestionNumber,
    decimal? CorrectRate,
    decimal? Difficulty,
    int? DifficultyLevel,
    decimal? Discrimination,
    bool IsCancelled);

public sealed record QuestionBankCourse(Guid CatalogCourseId, string Code, string Name);

public sealed record QuestionBankOutcome(Guid OutcomeId, Guid CatalogCourseId, string Code, string Description, int VersionNo);

public interface IQuestionBankService
{
    Task<QuestionBankResponse?> GetAsync(QuestionBankQuery query, CancellationToken cancellationToken);
}
