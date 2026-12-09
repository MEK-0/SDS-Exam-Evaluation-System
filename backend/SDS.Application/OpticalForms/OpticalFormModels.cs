// Boş optik form üretiminin servis sözleşmesini ve istek sınırlarını tanımlar.
using SDS.Application.Reports;

namespace SDS.Application.OpticalForms;

public interface IOpticalFormService
{
    Task<ReportFile?> GenerateForExamAsync(Guid examId, int? questionCount, bool showBooklet, CancellationToken cancellationToken);

    ReportFile GenerateBlank(int? questionCount, bool showBooklet);
}
