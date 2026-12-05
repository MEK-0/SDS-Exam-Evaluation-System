// Ders değerlendirme metinlerinin ve MÜDEK ders dosyasının API modellerini ve servis sözleşmesini tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.Reports;

public sealed class SaveCourseEvaluationRequest
{
    public const int MaximumTextLength = 4000;

    [StringLength(MaximumTextLength, ErrorMessage = "Ders değerlendirmesi en fazla 4000 karakter olabilir.")]
    public string? Evaluation { get; set; }

    [StringLength(MaximumTextLength, ErrorMessage = "Alınan önlemler en fazla 4000 karakter olabilir.")]
    public string? Measures { get; set; }
}

public sealed record CourseEvaluationResponse(
    Guid CourseId,
    string TermName,
    string? Evaluation,
    string? Measures,
    bool IsLocked,
    bool CanEdit,
    PreviousTermEvaluation? Previous);

public sealed record PreviousTermEvaluation(
    Guid CourseId,
    string TermName,
    string? Measures,
    IReadOnlyList<OutcomeTermComparisonLine> Outcomes);

public sealed record OutcomeTermComparisonLine(
    Guid OutcomeId,
    string Code,
    int VersionNo,
    string Description,
    decimal? PreviousSuccessRate,
    decimal? CurrentSuccessRate);

public interface ICourseFileService
{
    Task<CourseEvaluationResponse?> GetEvaluationAsync(Guid courseId, CancellationToken cancellationToken);

    Task<CourseEvaluationResponse?> SaveEvaluationAsync(Guid courseId, SaveCourseEvaluationRequest request, CancellationToken cancellationToken);

    Task<ReportFile?> ExportAsync(Guid courseId, ReportFormat format, bool anonymous, CancellationToken cancellationToken);
}
