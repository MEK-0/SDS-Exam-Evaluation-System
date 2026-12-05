// Rapor modelini yatay A4 sayfalı Word dosyasına yazar.
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

internal static class WordReportRenderer
{
    public static byte[] Render(ReportModel model)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var body = new Body();
            document.AddMainDocumentPart().Document = new Document(body);
            WriteContent(body, model);
            body.Append(WordElements.LandscapePage());
        }
        return stream.ToArray();
    }

    private static void WriteContent(Body body, ReportModel model)
    {
        foreach (var line in model.Header.TitleLines) body.Append(WordElements.Paragraph(line, true, 22, JustificationValues.Center));
        foreach (var field in model.Header.DocumentFields) body.Append(WordElements.Paragraph($"{field.Label}: {field.Value}", false, 16, JustificationValues.Right));
        foreach (var section in model.Sections)
        {
            body.Append(WordElements.Paragraph(section.Name, true, 22, JustificationValues.Left, true));
            foreach (var table in section.Tables)
            {
                if (table.Title is not null) body.Append(WordElements.Paragraph(table.Title, true, 18, JustificationValues.Left, true));
                foreach (var part in ReportTableSplitter.Split(table))
                {
                    if (part.Rows.Count == 0 && !part.HasHeader) continue;
                    body.Append(WordElements.Table(part));
                    body.Append(new Paragraph());
                }
            }
        }
    }
}
