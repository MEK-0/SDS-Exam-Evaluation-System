// Sınav kâğıdını yapay zekâyla ayrıştırır: PDF'i dosya olarak, Word'ü metin ve gömülü görsellerle gönderir; yanıtı kural tabanlı ayrıştırıcıyla aynı modele çevirip doğrular.
using System.Text;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using SDS.Application.AiSuggestions;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using Drawing = DocumentFormat.OpenXml.Drawing;

namespace SDS.Infrastructure.Ai;

public sealed class AiQuestionPaperParser(IAiClient aiClient) : IAiQuestionPaperParser
{
    public const int MaximumImageCount = 10;
    public const long MaximumImageBytes = 8 * 1024 * 1024;
    public const int MaximumTextLength = 120_000;
    private const int MaximumQuestionCount = 200;
    private const int MaximumReasonLength = 200;
    private const int MaximumPdfPages = 200;
    private const string OptionLetters = "ABCDE";
    private static readonly string[] KnownFields = ["number", "text", "options", "answer", "points"];
    private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = "image/png",
        ["image/jpeg"] = "image/jpeg",
        ["image/jpg"] = "image/jpeg",
        ["image/gif"] = "image/gif"
    };

    private const string SystemInstruction =
        "Sen bir sınav kâğıdı okuyucususun. Görevin kâğıttaki çoktan seçmeli soruları olduğu gibi çıkarmaktır. "
        + "Okuyamadığın ya da kâğıtta yazmayan cevap ve puan alanını BOŞ (null) bırak ve unreadable listesine {field, reason} olarak ekle; tahmin etme. "
        + "Cevabı yalnız kâğıtta yazılı veya işaretli ise doldur ve answerEvidence'a kâğıttaki ifadeyi aynen kopyala (ör. \"Doğru cevap: E\", cevap tablosundaki \"1 | E\" satırı, işaretli şık). "
        + "answerSource: kâğıtta işaretli ise marked_on_paper, cevap tablosundan ise answer_table, yoksa none. answerEvidencePage: kanıtın bulunduğu PDF sayfası. "
        + "Soruyu kendin ÇÖZME. Kâğıtta cevap yoksa answer=null, answerSource=none, answerEvidence boş olmalıdır. "
        + "Puanı yalnızca kâğıtta yazıyorsa ver ve pointsEvidence'a kâğıttaki ifadeyi aynen kopyala (ör. \"(10 puan)\", \"Her soru 4 puandır\"); yazmıyorsa points=null, pointsEvidence boş; uydurma. Denklem, tablo ve görsel içeren soruları metne dökerek yaz; okuyamadığın kısmı unreadable'a ekle. "
        + "field değeri yalnızca number, text, options, answer ya da points olabilir. Şık etiketleri A-E harfleridir. Yanıtı Türkçe tut ve yalnızca JSON şemasına uy.";

    private const string Schema =
        """
        {"type":"object","properties":{"questions":{"type":"array","items":{"type":"object","properties":{"number":{"type":"integer"},"text":{"type":["string","null"]},"options":{"type":"array","items":{"type":"object","properties":{"label":{"type":"string"},"text":{"type":["string","null"]}},"required":["label","text"]}},"answer":{"type":["string","null"]},"points":{"type":["number","null"]},"answerSource":{"type":"string","enum":["marked_on_paper","answer_table","none"]},"answerEvidence":{"type":["string","null"]},"answerEvidencePage":{"type":["integer","null"]},"pointsEvidence":{"type":["string","null"]},"page":{"type":["integer","null"]},"unreadable":{"type":"array","items":{"type":"object","properties":{"field":{"type":"string"},"reason":{"type":"string"}},"required":["field","reason"]}}},"required":["number","text","options","answer","points","answerSource","answerEvidence","pointsEvidence","unreadable"]}}},"required":["questions"]}
        """;

    public async Task<QuestionPaperParseResult> ParseAsync(byte[] content, QuestionPaperFormat format, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var isPdf = format == QuestionPaperFormat.Pdf;
        string? docxText = null;
        var request = isPdf ? BuildPdfRequest(content) : BuildDocxRequest(content, warnings, out docxText);
        var layer = isPdf ? ReadPdfTextLayer(content, cancellationToken) : TextLayer.FromDocument(docxText!);
        var json = await aiClient.GenerateJsonAsync(request, cancellationToken);
        return Normalize(json, isPdf, warnings, layer);
    }

    private static AiJsonRequest BuildPdfRequest(byte[] content)
    {
        var prompt = "Ekli PDF bir sınav kâğıdıdır. Her soruyu numarası, metni, şıkları, kâğıtta işaretliyse doğru cevabı ve puanıyla çıkar; "
            + "soruların bulunduğu sayfa numarasını page alanına yaz. Kâğıtta yazmayan alanı boş bırakıp unreadable'a ekle. Cevapları ve puanları yalnız kâğıttaki ifadeye dayandır; kanıtı answerEvidence ve pointsEvidence alanlarına aynen kopyala.";
        return new AiJsonRequest(SystemInstruction, prompt, Schema, new AiAttachment(content, "application/pdf"));
    }

    private static AiJsonRequest BuildDocxRequest(byte[] content, List<string> warnings, out string documentText)
    {
        var problem = QuestionPaperFileInspector.FindArchiveProblem(content);
        if (problem is not null) throw new InvalidOperationException(problem);
        var text = new StringBuilder();
        var images = new List<AiAttachment>();
        var skipped = 0;
        var imageBytes = 0L;
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var document = WordprocessingDocument.Open(stream, false);
            var main = document.MainDocumentPart;
            var body = main?.Document?.Body ?? throw new InvalidOperationException("Word dosyasında metin bölümü bulunamadı.");
            foreach (var paragraph in body.Descendants<Paragraph>())
            {
                var line = new StringBuilder(string.Concat(paragraph.Descendants<Text>().Select(item => item.Text)));
                foreach (var blip in paragraph.Descendants<Drawing.Blip>())
                {
                    var part = blip.Embed?.Value is { } id ? main!.GetPartById(id) as ImagePart : null;
                    if (part is null) continue;
                    if (!ImageTypes.TryGetValue(part.ContentType, out var mime))
                    {
                        skipped++;
                        line.Append(" [GÖRSEL gönderilmedi]");
                        continue;
                    }

                    using var source = part.GetStream();
                    using var copy = new MemoryStream();
                    source.CopyTo(copy);
                    if (images.Count >= MaximumImageCount || imageBytes + copy.Length > MaximumImageBytes)
                    {
                        skipped++;
                        line.Append(" [GÖRSEL gönderilmedi]");
                        continue;
                    }

                    imageBytes += copy.Length;
                    images.Add(new AiAttachment(copy.ToArray(), mime));
                    line.Append($" [GÖRSEL {images.Count}]");
                }

                if (line.Length > 0) text.AppendLine(line.ToString());
                if (text.Length > MaximumTextLength) throw new InvalidOperationException("Dosyadaki metin yapay zekâ ayrıştırma sınırını aşıyor.");
            }
        }
        catch (Exception exception) when (exception is not InvalidOperationException and not OperationCanceledException)
        {
            throw new InvalidOperationException("Word dosyası bozuk ya da desteklenmeyen yapıda olduğu için ayrıştırılamadı.");
        }

        documentText = text.ToString();
        if (text.Length == 0 && images.Count == 0) throw new InvalidOperationException("Word dosyasından metin ya da görsel okunamadı.");
        if (skipped > 0)
        {
            warnings.Add($"{skipped} görsel yapay zekâya gönderilmedi (en fazla {MaximumImageCount} görsel, toplam 8 MB; yalnız png/jpeg/gif). Bu görsellere bağlı sorular elle kontrol edilmelidir.");
        }

        var prompt = "Aşağıdaki metin bir sınav kâğıdının Word belgesinden alınmıştır. [GÖRSEL n] işaretleri metindeki yerlerini gösterir; "
            + "görseller bu mesajın ekinde metindeki sırayla (1, 2, 3...) verilmiştir. Her soruyu çıkar. page alanını null bırak. Cevap ve puan kanıtlarını bu metinden aynen kopyala.\n\n" + text;
        return new AiJsonRequest(SystemInstruction, prompt, Schema, null, images.Count > 0 ? images : null);
    }

    private static TextLayer ReadPdfTextLayer(byte[] content, CancellationToken cancellationToken)
    {
        var pages = new Dictionary<int, string>();
        var scanned = false;
        try
        {
            using var document = PdfDocument.Open(content, new ParsingOptions { FilterProvider = new BoundedPdfFilterProvider() });
            if (document.NumberOfPages > MaximumPdfPages) return TextLayer.None;
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = ContentOrderTextExtractor.GetText(document.GetPage(number));
                if (TextLayer.Normalize(text).Length == 0) scanned = true;
                else pages[number] = TextLayer.Normalize(text);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return TextLayer.None;
        }

        return new TextLayer(pages, scanned || pages.Count == 0);
    }

    internal sealed class TextLayer(IReadOnlyDictionary<int, string> pages, bool hasScannedPages)
    {
        public static readonly TextLayer None = new(new Dictionary<int, string>(), true);

        public static TextLayer FromDocument(string text) => new(new Dictionary<int, string> { [1] = Normalize(text) }, false);

        public static string Normalize(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var kept = value.Where(character => !char.IsWhiteSpace(character));
            return string.Concat(kept).ToLowerInvariant();
        }

        public bool Contains(string evidence, int? page)
        {
            var needle = Normalize(evidence);
            if (page is { } number && !pages.ContainsKey(number)) return true;
            if (page is null && hasScannedPages) return true;
            return pages.Values.Any(text => text.Contains(needle, StringComparison.Ordinal));
        }
    }

    internal static QuestionPaperParseResult Normalize(string json, bool paged, IReadOnlyList<string> inheritedWarnings, TextLayer? layer = null)
    {
        var dropped = 0;
        var warnings = inheritedWarnings.ToList();
        var questions = new List<ParsedPaperQuestion>();
        try
        {
            using var document = JsonDocument.Parse(json);
            var items = document.RootElement.GetProperty("questions").EnumerateArray().ToList();
            if (items.Count > MaximumQuestionCount) throw new AiClientException(AiFailure.InvalidResponse, AiMessages.InvalidResponse);
            foreach (var item in items)
            {
                var question = ReadQuestion(item, paged, warnings, layer, ref dropped);
                if (question is not null) questions.Add(question);
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new AiClientException(AiFailure.InvalidResponse, AiMessages.InvalidResponse);
        }

        if (questions.Count == 0) return QuestionPaperParseResult.Failed("Yapay zekâ kâğıtta soru bulamadı.", warnings);
        AddPaperWarnings(questions, warnings);
        return new QuestionPaperParseResult(true, null, questions.OrderBy(item => item.Number).ToList(), warnings, dropped);
    }

    private static ParsedPaperQuestion? ReadQuestion(JsonElement item, bool paged, List<string> warnings, TextLayer? layer, ref int dropped)
    {
        var number = item.GetProperty("number").GetInt32();
        if (number < 1 || number > MaximumQuestionCount)
        {
            warnings.Add($"Geçersiz soru numarası ({number}) yok sayıldı.");
            return null;
        }

        var unreadable = new List<UnreadableField>();
        if (item.TryGetProperty("unreadable", out var reported) && reported.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in reported.EnumerateArray())
            {
                var field = Text(entry, "field")?.Trim().ToLowerInvariant();
                if (field is null || !KnownFields.Contains(field)) continue;
                var reason = Text(entry, "reason")?.Trim() ?? "Okunamadı.";
                unreadable.Add(new UnreadableField(field, reason.Length > MaximumReasonLength ? reason[..MaximumReasonLength] : reason));
            }
        }

        var options = new List<ParsedPaperOption>();
        if (item.TryGetProperty("options", out var rawOptions) && rawOptions.ValueKind == JsonValueKind.Array)
        {
            foreach (var option in rawOptions.EnumerateArray())
            {
                var label = Text(option, "label")?.Trim().ToUpperInvariant() ?? string.Empty;
                if (label.Length != 1 || !OptionLetters.Contains(label[0]))
                {
                    unreadable.Add(new UnreadableField("options", $"Geçersiz şık etiketi reddedildi: '{Shorten(label)}'. Şıklar A-E olmalıdır."));
                    continue;
                }

                if (options.Any(existing => existing.Label == label))
                {
                    unreadable.Add(new UnreadableField("options", $"{label} şıkkı yinelendi; ilki tutuldu."));
                    continue;
                }

                options.Add(new ParsedPaperOption(label, Blank(Text(option, "text"))));
            }
        }

        var answer = Blank(Text(item, "answer"))?.ToUpperInvariant();
        if (answer is not null && (answer.Length != 1 || !OptionLetters.Contains(answer[0])))
        {
            unreadable.Add(new UnreadableField("answer", $"Geçersiz cevap reddedildi: '{Shorten(answer)}'. Cevap A-E olmalıdır."));
            answer = null;
        }

        var source = Blank(Text(item, "answerSource"))?.ToLowerInvariant();
        var evidence = Blank(Text(item, "answerEvidence"));
        int? evidencePage = item.TryGetProperty("answerEvidencePage", out var rawEvidencePage) && rawEvidencePage.ValueKind == JsonValueKind.Number && rawEvidencePage.TryGetInt32(out var evidenceValue) && evidenceValue > 0 ? evidenceValue : null;
        if (answer is not null)
        {
            var rejection = RejectAnswer(answer, source, evidence, evidencePage, layer);
            if (rejection is not null)
            {
                unreadable.RemoveAll(entry => entry.Field == "answer");
                unreadable.Add(new UnreadableField("answer", rejection));
                answer = null;
                dropped++;
            }
        }

        if (answer is null)
        {
            source = null;
            evidence = null;
            evidencePage = null;
        }
        else if (!paged)
        {
            evidencePage = null;
        }

        if (answer is null && !unreadable.Any(entry => entry.Field == "answer")) unreadable.Add(new UnreadableField("answer", "Kâğıtta işaretli doğru cevap bulunamadı."));
        decimal? points = item.TryGetProperty("points", out var rawPoints) && rawPoints.ValueKind == JsonValueKind.Number ? rawPoints.GetDecimal() : null;
        if (points is < 0 or > 1000)
        {
            unreadable.Add(new UnreadableField("points", "Geçersiz puan reddedildi."));
            points = null;
        }

        if (points is not null)
        {
            var pointsEvidence = Blank(Text(item, "pointsEvidence"));
            var pointsRejection = pointsEvidence is null
                ? "Kâğıtta puan yazmıyor."
                : layer is not null && !layer.Contains(pointsEvidence, null) ? "Puan kanıtı kâğıtta bulunamadı." : null;
            if (pointsRejection is not null)
            {
                unreadable.RemoveAll(entry => entry.Field == "points");
                unreadable.Add(new UnreadableField("points", pointsRejection));
                points = null;
                dropped++;
            }
        }

        if (points is null && !unreadable.Any(entry => entry.Field == "points")) unreadable.Add(new UnreadableField("points", "Kâğıtta puan yazmıyor."));
        var text = Blank(Text(item, "text"));
        if (text is null && !unreadable.Any(entry => entry.Field == "text")) unreadable.Add(new UnreadableField("text", "Soru metni okunamadı."));
        int? page = paged && item.TryGetProperty("page", out var rawPage) && rawPage.ValueKind == JsonValueKind.Number && rawPage.TryGetInt32(out var value) && value > 0 ? value : null;
        return new ParsedPaperQuestion(number, text, options, answer, points, unreadable, [], page, source, evidence, evidencePage);
    }

    private static string? RejectAnswer(string answer, string? source, string? evidence, int? evidencePage, TextLayer? layer)
    {
        if (source is not ("marked_on_paper" or "answer_table") || evidence is null) return "Kâğıtta işaretli doğru cevap bulunamadı.";
        var pattern = $@"(?<![\p{{L}}\p{{N}}]){answer}(?![\p{{L}}\p{{N}}])";
        if (!System.Text.RegularExpressions.Regex.IsMatch(evidence, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))) return "Cevap kanıtı doğrulanamadı.";
        if (layer is not null && !layer.Contains(evidence, evidencePage)) return "Kanıt kâğıtta bulunamadı.";
        return null;
    }

    private static void AddPaperWarnings(IReadOnlyList<ParsedPaperQuestion> questions, List<string> warnings)
    {
        var duplicates = questions.GroupBy(item => item.Number).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicates.Count > 0) warnings.Add($"Yinelenen soru numaraları var: {string.Join(", ", duplicates)}. Onaylamadan önce düzeltin.");
        if (questions.All(item => item.Points.HasValue))
        {
            var total = questions.Sum(item => item.Points!.Value);
            if (total != 100m) warnings.Add($"Puanların toplamı 100 değil ({total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}).");
        }

        var unread = questions.Sum(item => item.Unreadable.Count);
        if (unread > 0) warnings.Add($"{unread} alan okunamadı ya da kâğıtta yok; kırmızı alanları kontrol edip düzeltin.");
    }

    private static string? Text(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Shorten(string value) => value.Length > 10 ? value[..10] : value;
}
