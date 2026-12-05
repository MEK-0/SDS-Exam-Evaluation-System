// PDF (PdfPig) ve Word (OpenXML) soru kâğıdından satırları yerel olarak çıkarıp kural tabanlı ayrıştırıcıya verir.
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;
using Math = DocumentFormat.OpenXml.Math;

namespace SDS.Infrastructure.Importing;

public sealed class QuestionPaperParser : IQuestionPaperParser
{
    public const int MaximumPageCount = 50;
    private const int MaximumLineCount = 20_000;
    private const int MaximumCharacterCount = 500_000;

    public Task<QuestionPaperParseResult> ParseAsync(byte[] content, QuestionPaperFormat format, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(format == QuestionPaperFormat.Pdf ? ParsePdf(content, cancellationToken) : ParseDocx(content, cancellationToken));
    }

    private static QuestionPaperParseResult ParsePdf(byte[] content, CancellationToken cancellationToken)
    {
        var lines = new List<PaperLine>();
        var warnings = new List<string>();
        var filters = new BoundedPdfFilterProvider();
        try
        {
            using var document = PdfDocument.Open(content, new ParsingOptions { FilterProvider = filters });
            if (document.NumberOfPages > MaximumPageCount) return QuestionPaperParseResult.Failed($"Dosya {MaximumPageCount} sayfa sınırını aşıyor.");
            var characters = 0;
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.GetPage(number);
                if (page.GetImages().Any()) warnings.Add($"Sayfa {number}: görseller okunmadı.");
                var text = ContentOrderTextExtractor.GetText(page);
                if (string.IsNullOrWhiteSpace(text))
                {
                    warnings.Add($"Sayfa {number}: metin çıkarılamadı (taranmış görsel olabilir).");
                    continue;
                }

                characters += text.Length;
                if (characters > MaximumCharacterCount) return QuestionPaperParseResult.Failed("Dosyadaki metin ayrıştırma sınırını aşıyor.");
                lines.AddRange(text.Split('\n').Select(item => new PaperLine(item.TrimEnd('\r'))));
                if (lines.Count > MaximumLineCount) return QuestionPaperParseResult.Failed("Dosyadaki metin ayrıştırma sınırını aşıyor.");
            }
        }
        catch (PdfDocumentEncryptedException)
        {
            return QuestionPaperParseResult.Failed(filters.Problem ?? "PDF dosyası parola korumalı olduğu için ayrıştırılamadı.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return QuestionPaperParseResult.Failed(filters.Problem ?? "PDF dosyası bozuk ya da desteklenmeyen yapıda olduğu için ayrıştırılamadı.");
        }

        if (filters.Problem is not null) return QuestionPaperParseResult.Failed(filters.Problem);
        if (lines.Count == 0) return QuestionPaperParseResult.Failed("Dosyadan metin çıkarılamadı (taranmış görsel olabilir).", warnings);
        return QuestionPaperTextParser.Parse(lines, warnings);
    }

    private static QuestionPaperParseResult ParseDocx(byte[] content, CancellationToken cancellationToken)
    {
        if (QuestionPaperFileInspector.IsCompoundFile(content)) return QuestionPaperParseResult.Failed("Word dosyası parola korumalı olduğu için ayrıştırılamadı.");
        var problem = QuestionPaperFileInspector.FindArchiveProblem(content);
        if (problem is not null) return QuestionPaperParseResult.Failed(problem);
        var lines = new List<PaperLine>();
        var warnings = new List<string>();
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var document = WordprocessingDocument.Open(stream, false);
            var main = document.MainDocumentPart;
            var body = main?.Document?.Body;
            if (body is null) return QuestionPaperParseResult.Failed("Word dosyasında metin bölümü bulunamadı.");
            var numberedStyles = ReadNumberedStyles(main!);
            var characters = 0;
            foreach (var paragraph in body.Descendants<Paragraph>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (paragraph.Ancestors<TextBoxContent>().Any()) continue;
                var extracted = ReadParagraph(paragraph, IsAutoNumbered(paragraph, numberedStyles));
                if (extracted.Any(item => item.Problem == PaperLineProblem.AutoNumbering))
                {
                    warnings.Add("Belgede Word otomatik numaralandırması var; bu numara ve şık harfleri okunamadı. Elle yazın ya da PDF olarak kaydedip yükleyin.");
                }

                lines.AddRange(extracted);
                characters += extracted.Sum(item => item.Text.Length);
                if (lines.Count > MaximumLineCount || characters > MaximumCharacterCount) return QuestionPaperParseResult.Failed("Dosyadaki metin ayrıştırma sınırını aşıyor.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return QuestionPaperParseResult.Failed("Word dosyası bozuk ya da desteklenmeyen yapıda olduğu için ayrıştırılamadı.");
        }

        return QuestionPaperTextParser.Parse(lines, warnings);
    }

    private static HashSet<string> ReadNumberedStyles(MainDocumentPart main)
    {
        var styles = main.StyleDefinitionsPart?.Styles?.Elements<Style>().Where(item => item.StyleId?.Value is not null).ToList() ?? [];
        var numbered = styles
            .Where(item => item.StyleParagraphProperties?.NumberingProperties is not null)
            .Select(item => item.StyleId!.Value!)
            .ToHashSet(StringComparer.Ordinal);
        var added = true;
        while (added)
        {
            added = false;
            foreach (var style in styles)
            {
                var parent = style.BasedOn?.Val?.Value;
                if (parent is not null && numbered.Contains(parent)) added |= numbered.Add(style.StyleId!.Value!);
            }
        }

        return numbered;
    }

    private static bool IsAutoNumbered(Paragraph paragraph, HashSet<string> numberedStyles)
    {
        var numbering = paragraph.ParagraphProperties?.NumberingProperties;
        if (numbering is not null) return numbering.NumberingId?.Val?.Value != 0;
        var style = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
        return style is not null && numberedStyles.Contains(style);
    }

    private static List<PaperLine> ReadParagraph(Paragraph paragraph, bool autoNumbered)
    {
        var lines = new List<PaperLine>();
        var text = new StringBuilder();
        var problem = PaperLineProblem.None;
        var inTable = paragraph.Ancestors<Table>().Any();

        void Flush()
        {
            var value = text.ToString();
            var effective = autoNumbered && value.Trim().Length > 0 ? PaperLineProblem.AutoNumbering : problem;
            if (value.Trim().Length > 0 || effective != PaperLineProblem.None) lines.Add(new PaperLine(value, effective, inTable));
            text.Clear();
            problem = PaperLineProblem.None;
        }

        void Visit(OpenXmlElement element)
        {
            switch (element)
            {
                case Math.OfficeMath or Math.Paragraph:
                    problem = PaperLineProblem.Equation;
                    return;
                case Drawing or Picture or EmbeddedObject or AlternateContent:
                    problem = problem == PaperLineProblem.None ? PaperLineProblem.Graphic : problem;
                    return;
                case SymbolChar:
                    problem = PaperLineProblem.Symbol;
                    return;
                case DeletedRun or ParagraphProperties or RunProperties:
                    return;
                case Text value:
                    text.Append(value.Text);
                    return;
                case TabChar:
                    text.Append('\t');
                    return;
                case Break or CarriageReturn:
                    Flush();
                    return;
                case Run run when run.RunProperties?.VerticalTextAlignment?.Val?.Value is { } alignment && alignment != VerticalPositionValues.Baseline:
                    problem = PaperLineProblem.Script;
                    break;
            }

            foreach (var child in element.ChildElements) Visit(child);
        }

        foreach (var child in paragraph.ChildElements) Visit(child);
        Flush();
        return lines;
    }
}
