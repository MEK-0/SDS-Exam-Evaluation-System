// Dersin bileşen sonuçlarını değerlendirme planına göre dönem raporuna dönüştürür; kapanmış dönemde sabitlenmiş sonuçları okur.
using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.Imports;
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
        var response = TermReportBuilder.BuildResponse(computation.Students, computation.Plan.Weights);
        return response with { OutcomeNotice = await builder.GetOutcomeNoticeAsync(courseId, cancellationToken) };
    }

    public async Task<byte[]?> ExportAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var response = await GetAsync(courseId, cancellationToken);
        if (response is null) return null;
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Dönem Değerlendirme");
        sheet.Cell(1, 1).Value = "Dönem Değerlendirme";
        var columns = BuildColumns(response.Components ?? []);
        for (var column = 0; column < columns.Count; column++) sheet.Cell(2, column + 1).Value = columns[column].Header;
        var row = 3;
        foreach (var student in response.Students)
        {
            sheet.Cell(row, 1).SetValue(student.StudentNumber).Style.NumberFormat.Format = "@";
            for (var column = 1; column < columns.Count; column++) sheet.Cell(row, column + 1).Value = columns[column].Value(student);
            row++;
        }
        var summaryRow = row + 1;
        sheet.Cell(summaryRow, 1).Value = "Toplam Öğrenci";
        sheet.Cell(summaryRow, 2).Value = response.Summary.TotalStudents;
        sheet.Cell(summaryRow + 1, 1).Value = "Değerlendirilen";
        sheet.Cell(summaryRow + 1, 2).Value = response.Summary.ParticipatingStudents;
        sheet.Cell(summaryRow + 2, 1).Value = "Hiçbir Sınava Girmeyen";
        sheet.Cell(summaryRow + 2, 2).Value = response.Summary.NeverAttendedStudents.HasValue ? response.Summary.NeverAttendedStudents.Value : "-";
        sheet.Columns().AdjustToContents();
        if (response.OutcomeNotice is not null) sheet.Cell(summaryRow + 4, 1).Value = response.OutcomeNotice.Message;
        sheet.SheetView.FreezeRows(2);
        sheet.Range(1, 1, 2, columns.Count).Style.Font.Bold = true;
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
            .Select(item => new TermStudentResponse(item.StudentNumber, item.StudentName, item.MidtermScore, item.FinalScore, item.MakeUpScore, item.EffectiveExamScore, item.WeightedScore, item.LetterGrade, item.WeightedScore.HasValue ? "Değerlendirildi" : "Eksik veri", item.ProjectScore, item.HomeworkScore, item.PracticeScore, item.QuizScore, item.NeverAttended))
            .ToList();
        var first = rows[0];
        var weights = new AssessmentWeights(first.MidtermWeight, first.FinalWeight, first.ProjectWeight, first.HomeworkWeight, first.PracticeWeight, first.QuizWeight);
        return TermReportBuilder.BuildResponse(students, weights) with { IsFrozen = true };
    }

    private static List<ReportColumn> BuildColumns(IReadOnlyCollection<TermComponentResponse> components)
    {
        var columns = new List<ReportColumn>
        {
            new("Öğrenci No", item => item.StudentNumber),
            new("Ad Soyad", item => item.StudentName)
        };
        foreach (var component in components)
        {
            var title = $"{ExamTypeCodes.GetDisplayName(component.Component)} (%{component.Weight.ToString("0.##", CultureInfo.GetCultureInfo("tr-TR"))})";
            if (component.Component == ExamType.Final)
            {
                columns.Add(new ReportColumn(title, item => item.FinalScore));
                columns.Add(new ReportColumn("Büt.", item => item.MakeUpScore));
                columns.Add(new ReportColumn("Eff. Sınav", item => item.EffectiveExamScore));
                continue;
            }
            var type = component.Component;
            columns.Add(new ReportColumn(title, item => TermReportBuilder.ScoreOf(item, type)));
        }
        columns.Add(new ReportColumn("Ağ. Ort.", item => item.WeightedScore));
        columns.Add(new ReportColumn("Harf", item => item.LetterGrade ?? "-"));
        return columns;
    }

    private sealed record ReportColumn(string Header, Func<TermStudentResponse, XLCellValue> Value);
}
