// Dersin vize, final ve bütünleme sonuçlarını dönemin not kuralı sürümüyle dönem raporuna dönüştürür.
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TermAnalysisService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : ITermAnalysisService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<TermAnalysisResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var computation = await new TermReportBuilder(dbContext, policies).ComputeAsync(courseId, true, cancellationToken);
        return computation is null ? null : TermReportBuilder.BuildResponse(computation.Students, computation.Policy.MidtermWeight, computation.Policy.FinalWeight);
    }

    public async Task<byte[]?> ExportAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await GetAsync(courseId, cancellationToken);
        if (response is null) return null;
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Dönem Değerlendirme");
        sheet.Cell(1, 1).Value = "Dönem Değerlendirme";
        var headers = new[] { "Öğrenci No", "Ad Soyad", "Vize", "Final", "Büt.", "Eff. Sınav", "Ağ. Ort.", "Harf" };
        for (var column = 0; column < headers.Length; column++) sheet.Cell(2, column + 1).Value = headers[column];
        var row = 3;
        foreach (var student in response.Students)
        {
            sheet.Cell(row, 1).SetValue(student.StudentNumber).Style.NumberFormat.Format = "@";
            sheet.Cell(row, 2).Value = student.StudentName;
            sheet.Cell(row, 3).Value = student.MidtermScore;
            sheet.Cell(row, 4).Value = student.FinalScore;
            sheet.Cell(row, 5).Value = student.MakeUpScore;
            sheet.Cell(row, 6).Value = student.EffectiveExamScore;
            sheet.Cell(row, 7).Value = student.WeightedScore;
            sheet.Cell(row, 8).Value = student.LetterGrade ?? "-";
            row++;
        }
        sheet.Columns().AdjustToContents();
        sheet.SheetView.FreezeRows(2);
        sheet.Range(1, 1, 2, headers.Length).Style.Font.Bold = true;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
