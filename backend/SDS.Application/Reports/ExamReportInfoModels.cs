// Sınav raporuna girilen sınav tarihi ve değerlendirme metninin API modellerini tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.Reports;

public sealed class SaveExamReportInfoRequest
{
    public const int MaximumNoteLength = 2000;

    public DateOnly? ExamDate { get; set; }

    [StringLength(MaximumNoteLength, ErrorMessage = "Sınavın değerlendirmesi en fazla 2000 karakter olabilir.")]
    public string? EvaluationNote { get; set; }
}

public sealed record ExamReportInfoResponse(Guid ExamId, DateOnly? ExamDate, string? EvaluationNote, bool IsLocked = false);

public interface IExamReportInfoService
{
    Task<ExamReportInfoResponse?> GetAsync(Guid examId, CancellationToken cancellationToken);
    Task<ExamReportInfoResponse?> SaveAsync(Guid examId, SaveExamReportInfoRequest request, CancellationToken cancellationToken);
}
