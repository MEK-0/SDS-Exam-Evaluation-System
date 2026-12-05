// Rapor modelini istenen dosya biçiminin oluşturucusuna yönlendirir.
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

public static class ReportRenderer
{
    public static byte[] Render(ReportModel model, ReportFormat format)
    {
        return format switch
        {
            ReportFormat.Pdf => PdfReportRenderer.Render(model),
            ReportFormat.Docx => WordReportRenderer.Render(model),
            _ => ExcelReportRenderer.Render(model)
        };
    }
}
