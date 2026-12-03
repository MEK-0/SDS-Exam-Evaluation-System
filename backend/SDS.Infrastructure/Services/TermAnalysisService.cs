// Dersin vize, final ve bütünleme sonuçlarını dönem raporuna dönüştürür; kapanmış dönemde sabitlenmiş sonuçları okur.
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Security;
using SDS.Application.TermAnalysis;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TermAnalysisService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IGradingPolicyReader? policyReader = null) : ITermAnalysisService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    public async Task<TermAnalysisResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var course = await dbContext.Courses.AsNoTracking().Include(item => item.Term).SingleOrDefaultAsync(item => item.Id == courseId, cancellationToken);
        if (course is null) return null;
        var builder = new TermReportBuilder(dbContext, policies);
        if (course.Term.Status != TermStatus.Open)
        {
            var frozen = await ReadFrozenAsync(courseId, cancellationToken);
            if (frozen is not null) return frozen with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) };
        }
        var computation = await builder.ComputeAsync(courseId, true, cancellationToken);
        if (computation is null) return null;
        var response = TermReportBuilder.BuildResponse(computation.Students, computation.Policy.MidtermWeight, computation.Policy.FinalWeight);
        return response with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) };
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
        if (response.OutcomeNotice is not null) sheet.Cell(row + 1, 1).Value = response.OutcomeNotice.Message;
        sheet.SheetView.FreezeRows(2);
        sheet.Range(1, 1, 2, headers.Length).Style.Font.Bold = true;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private async Task<TermAnalysisResponse?> ReadFrozenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TermResults.AsNoTracking().Where(item => item.CourseId == courseId).ToListAsync(cancellationToken);
        if (rows.Count == 0) return null;
        var students = rows
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .Select(item => new TermStudentResponse(item.StudentNumber, item.StudentName, item.MidtermScore, item.FinalScore, item.MakeUpScore, item.EffectiveExamScore, item.WeightedScore, item.LetterGrade, item.WeightedScore.HasValue ? "Değerlendirildi" : "Eksik veri"))
            .ToList();
        return TermReportBuilder.BuildResponse(students, rows[0].MidtermWeight, rows[0].FinalWeight) with { IsFrozen = true };
    }
}
