// Rapor testleri için tamamlanmış sınav düzeneği ile Excel, PDF ve Word okuma yardımcılarını sağlar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using SDS.Application.LearningOutcomes;
using SDS.Domain.Entities;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

internal static class ReportTestSupport
{
    public const string TurkishName = "ĞÜŞİÖÇ ğüşıöç";

    public static async Task<Guid> PrepareExamAsync(ScoringFixture fixture, bool complete = true)
    {
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync("100000001", "A", "AAAA");
        await fixture.AddStudentAsync("100000002", "A", "AAAB");
        await fixture.AddStudentAsync("100000003", "A", "ABBB");
        var absent = await fixture.AddStudentAsync("100000004", "A", "AAAA");
        var match = await fixture.Context.StudentMatches.SingleAsync(item => item.ImportedStudentId == absent);
        match.OpticalExamRecordId = null;
        match.OpticalExamRecord = null;
        match.Status = StudentMatchStatus.Absent;
        match.IsAbsent = true;
        var named = await fixture.Context.ImportedStudents.SingleAsync(item => item.StudentNumber == "100000001");
        named.FirstName = "ĞÜŞİÖÇ";
        named.LastName = "ğüşıöç";
        await fixture.Context.SaveChangesAsync();
        await fixture.CalculateAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
        if (!complete) return outcome!.Id;
        var mappings = new SaveLearningOutcomeMappingsRequest
        {
            Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2, 3, 4] }]
        };
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, new CompleteExamRequest { LearningOutcomeMappings = mappings }, default);
        return outcome.Id;
    }

    public static XLWorkbook Workbook(byte[] content)
    {
        return new XLWorkbook(new MemoryStream(content));
    }

    public static IXLRow RowStartingWith(IXLWorksheet sheet, string value)
    {
        return sheet.RowsUsed().First(row => row.Cell(1).GetString() == value);
    }

    public static decimal NumberBeside(IXLWorksheet sheet, string label)
    {
        return RowStartingWith(sheet, label).Cell(2).GetValue<decimal>();
    }

    public static string PdfText(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join(" ", document.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text));
    }

    public static IReadOnlyList<IReadOnlyList<string>> WordRows(byte[] content)
    {
        using var document = WordprocessingDocument.Open(new MemoryStream(content), false);
        return document.MainDocumentPart!.Document.Body!
            .Descendants<TableRow>()
            .Select(row => (IReadOnlyList<string>)row.Elements<TableCell>().Select(cell => cell.InnerText).ToList())
            .ToList();
    }

    public static string WordText(byte[] content)
    {
        using var document = WordprocessingDocument.Open(new MemoryStream(content), false);
        return string.Join("\n", document.MainDocumentPart!.Document.Body!.Descendants<Paragraph>().Select(item => item.InnerText));
    }

    public static void AssertValidWord(byte[] content)
    {
        using var document = WordprocessingDocument.Open(new MemoryStream(content), false);
        Assert.Empty(new OpenXmlValidator().Validate(document).Select(item => $"{item.Path?.XPath}: {item.Description}"));
    }
}
