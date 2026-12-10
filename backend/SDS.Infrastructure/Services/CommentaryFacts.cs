// Sınav analizinden yalnızca toplu istatistikleri alır; yapay zekâ isteğini kurar, yanıtı doğrular ve rapor metnini oluşturur.
using System.Globalization;
using System.Text;
using System.Text.Json;
using SDS.Application.AiSuggestions;
using SDS.Application.Analysis;
using SDS.Application.ExamCommentary;

namespace SDS.Infrastructure.Services;

internal sealed record DistractorFact(string Booklet, string Option, decimal Percent);

internal sealed record QuestionFact(
    int Number,
    decimal SuccessRate,
    decimal? WrongRate,
    decimal? BlankRate,
    decimal? Difficulty,
    decimal? Discrimination,
    string? DiscriminationNote,
    IReadOnlyList<DistractorFact> MostChosenWrong,
    string? Text);

internal sealed record OutcomeFact(string Code, string Description, decimal? SuccessRate, IReadOnlyList<int> Questions);

internal sealed record CommentaryFacts(
    string ExamType,
    int QuestionCount,
    int ParticipatingStudents,
    decimal? Average,
    decimal? SuccessRate,
    IReadOnlyList<OutcomeFact> Outcomes,
    IReadOnlyList<QuestionFact> Questions);

internal static class CommentaryFactsBuilder
{
    private const int MaximumQuestionTextLength = 400;

    public const string SystemInstruction =
        "Sen bir ölçme-değerlendirme uzmanısın. Sana bir sınavın yalnızca TOPLU istatistikleri verilir. "
        + "Yalnızca verilen sayıları kullan; hiçbir sayı, oran, soru numarası ya da ÖÇ kodu uydurma. "
        + "Önce 1-2 paragraflık genel bir değerlendirme yaz (summary): öğrencilerin en çok zorlandığı ÖÇ'leri başarı oranlarıyla, "
        + "en çok yanlış yapılan soruları, ayırt ediciliği düşük veya negatif soruları ve öğrencilerin çoğunun aynı yanlış şıkkı seçtiği soruları anlat. "
        + "Sonra 3-5 maddelik iyileştirme önerisi yaz (suggestions). Her madde ilgili soru numaralarını (questionNumbers), ÖÇ kodlarını (outcomeCodes), "
        + "gerekçe olarak kullandığın oranı (rate, yüzde puan olarak, yalnızca verilen bir değerden) ve tek cümlelik önerini (text) içersin. "
        + "text alanında soru numarasını ve oranı tekrar yazma; yalnızca gerekçeyi ve öneriyi yaz. Yanıt Türkçe olsun.";

    public const string Schema =
        """
        {"type":"object","properties":{"summary":{"type":"string"},"suggestions":{"type":"array","items":{"type":"object","properties":{"questionNumbers":{"type":"array","items":{"type":"integer"}},"outcomeCodes":{"type":"array","items":{"type":"string"}},"rate":{"type":"number"},"text":{"type":"string"}},"required":["questionNumbers","outcomeCodes","text"]}}},"required":["summary","suggestions"]}
        """;

    public static CommentaryFacts Build(AnalysisResponse analysis, IReadOnlyDictionary<int, string> questionTexts)
    {
        var questions = analysis.Questions
            .Where(item => item.ParticipatingCount > 0)
            .OrderBy(item => item.QuestionNumber)
            .Select(item => new QuestionFact(
                item.QuestionNumber,
                item.SuccessRate,
                item.WrongRate,
                item.BlankRate,
                item.Difficulty,
                item.Discrimination,
                item.DiscriminationNote,
                MostChosenWrong(analysis, item.QuestionNumber),
                questionTexts.GetValueOrDefault(item.QuestionNumber)))
            .ToList();
        var outcomes = analysis.LearningOutcomes
            .Where(item => !string.IsNullOrWhiteSpace(item.Code))
            .Select(item => new OutcomeFact(item.Code, item.Description, item.RoundedSuccessRate ?? item.SuccessRate, item.QuestionNumbers.OrderBy(number => number).ToList()))
            .ToList();
        return new CommentaryFacts(
            analysis.General.ExamType,
            analysis.General.QuestionCount,
            analysis.Summary.ParticipatingStudents,
            analysis.Summary.Average,
            analysis.Summary.SuccessRate,
            outcomes,
            questions);
    }

    public static AiJsonRequest BuildRequest(CommentaryFacts facts)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var prompt = "Sınavın toplu istatistikleri (JSON). Oranlar yüzdedir:\n" + JsonSerializer.Serialize(facts, options);
        return new AiJsonRequest(SystemInstruction, prompt, Schema);
    }

    public static string? TrimQuestionText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        return trimmed.Length <= MaximumQuestionTextLength ? trimmed : trimmed[..MaximumQuestionTextLength];
    }

    private static List<DistractorFact> MostChosenWrong(AnalysisResponse analysis, int questionNumber)
    {
        return analysis.Choices
            .Where(item => item.QuestionNumber == questionNumber && item.ParticipatingCount > 0)
            .Select(item => (item.BookletCode, Choice: item.Choices.Where(choice => !choice.IsCorrect && choice.Percentage > 0).OrderByDescending(choice => choice.Percentage).FirstOrDefault()))
            .Where(item => item.Choice is not null)
            .Select(item => new DistractorFact(item.BookletCode, item.Choice!.Option, item.Choice.Percentage))
            .ToList();
    }
}

internal sealed record ReturnedCommentary(string Summary, IReadOnlyList<ReturnedSuggestion> Suggestions, IReadOnlyList<string>? Strengths = null, IReadOnlyList<string>? Weaknesses = null);

internal sealed record ReturnedSuggestion(IReadOnlyList<int>? QuestionNumbers, IReadOnlyList<string>? OutcomeCodes, decimal? Rate, string? Text);

internal static class CommentaryValidator
{
    public const int MaximumSuggestions = 5;
        private const int MaximumSuggestionLength = 600;
    private static readonly CultureInfo Turkish = new("tr-TR");

    public static ReturnedCommentary Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var summary = root.TryGetProperty("summary", out var summaryValue) && summaryValue.ValueKind == JsonValueKind.String ? summaryValue.GetString() ?? string.Empty : string.Empty;
            var items = new List<ReturnedSuggestion>();
            if (root.TryGetProperty("suggestions", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray()) items.Add(ReadSuggestion(item));
            }
            return new ReturnedCommentary(summary.Trim(), items, ReadTexts(root, "strengths"), ReadTexts(root, "weaknesses"));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException(AiMessages.InvalidResponse);
        }
    }

    public static List<CommentarySuggestion> Validate(IReadOnlyList<ReturnedSuggestion> returned, CommentaryFacts facts)
    {
        var questions = facts.Questions.ToDictionary(item => item.Number);
        var outcomes = facts.Outcomes.GroupBy(item => item.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(item => item.Key, item => item.First(), StringComparer.OrdinalIgnoreCase);
        var accepted = new List<CommentarySuggestion>();
        foreach (var item in returned)
        {
            var numbers = (item.QuestionNumbers ?? []).Distinct().OrderBy(number => number).ToList();
            var codes = (item.OutcomeCodes ?? []).Select(code => code.Trim()).Where(code => code.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var text = item.Text?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            if (numbers.Count == 0 && codes.Count == 0) continue;
            if (numbers.Any(number => !questions.ContainsKey(number))) continue;
            if (codes.Any(code => !outcomes.ContainsKey(code))) continue;
            var canonicalCodes = codes.Select(code => outcomes[code].Code).ToList();
            var rate = CheckedRate(item.Rate, numbers.Select(number => questions[number]).ToList(), canonicalCodes.Select(code => outcomes[code]).ToList());
            accepted.Add(new CommentarySuggestion(numbers, canonicalCodes, rate, text.Length <= MaximumSuggestionLength ? text : text[..MaximumSuggestionLength]));
            if (accepted.Count == MaximumSuggestions) break;
        }
        return accepted;
    }

    public static string Compose(string summary, IReadOnlyList<CommentarySuggestion> suggestions, IReadOnlyList<string>? strengths = null, IReadOnlyList<string>? weaknesses = null)
    {
        var text = new StringBuilder(summary.Trim());
        AppendList(text, "Güçlü Yönler:", strengths);
        AppendList(text, "Zayıf Yönler:", weaknesses);
        if (suggestions.Count == 0) return text.ToString();
        text.Append("\n\nİyileştirme Önerileri:");
        for (var index = 0; index < suggestions.Count; index++)
        {
            text.Append("\n• ").Append(Label(suggestions[index])).Append(suggestions[index].Text);
        }
        return text.ToString();
    }

    public static string Limit(string text)
    {
        return text.Length <= MaximumSuggestionLength ? text : text[..MaximumSuggestionLength];
    }

    private static List<string> ReadTexts(JsonElement root, string name)
    {
        var texts = new List<string>();
        if (!root.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return texts;
        foreach (var item in list.EnumerateArray())
        {
            var value = item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
            if (!string.IsNullOrEmpty(value)) texts.Add(Limit(value));
            if (texts.Count == MaximumSuggestions) break;
        }
        return texts;
    }

    private static ReturnedSuggestion ReadSuggestion(JsonElement item)
    {
        var numbers = new List<int>();
        if (item.TryGetProperty("questionNumbers", out var numberList) && numberList.ValueKind == JsonValueKind.Array)
        {
            foreach (var number in numberList.EnumerateArray())
            {
                if (number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var value)) numbers.Add(value);
                else numbers.Add(int.MinValue);
            }
        }
        var codes = new List<string>();
        if (item.TryGetProperty("outcomeCodes", out var codeList) && codeList.ValueKind == JsonValueKind.Array)
        {
            foreach (var code in codeList.EnumerateArray()) codes.Add(code.ValueKind == JsonValueKind.String ? code.GetString() ?? string.Empty : string.Empty);
        }
        decimal? rate = item.TryGetProperty("rate", out var rateValue) && rateValue.ValueKind == JsonValueKind.Number && rateValue.TryGetDecimal(out var parsed) ? parsed : null;
        var text = item.TryGetProperty("text", out var textValue) && textValue.ValueKind == JsonValueKind.String ? textValue.GetString() : null;
        return new ReturnedSuggestion(numbers, codes, rate, text);
    }

    private static decimal? CheckedRate(decimal? rate, IReadOnlyList<QuestionFact> questions, IReadOnlyList<OutcomeFact> outcomes)
    {
        var allowed = new List<decimal>();
        foreach (var question in questions)
        {
            allowed.Add(question.SuccessRate);
            if (question.WrongRate.HasValue) allowed.Add(question.WrongRate.Value);
            if (question.BlankRate.HasValue) allowed.Add(question.BlankRate.Value);
            allowed.AddRange(question.MostChosenWrong.Select(item => item.Percent));
        }
        foreach (var outcome in outcomes)
        {
            if (outcome.SuccessRate.HasValue) allowed.Add(outcome.SuccessRate.Value);
        }
        decimal? fallback = null;
        if (questions.Count == 1) fallback = questions[0].SuccessRate;
        else if (questions.Count == 0 && outcomes.Count == 1) fallback = outcomes[0].SuccessRate;
        return CommentaryWorkflow.CheckedRate(rate, allowed, fallback);
    }

    private static void AppendList(StringBuilder text, string heading, IReadOnlyList<string>? items)
    {
        if (items is null || items.Count == 0) return;
        text.Append("\n\n").Append(heading);
        foreach (var item in items) text.Append("\n• ").Append(item);
    }

    private static string Label(CommentarySuggestion suggestion)
    {
        var parts = new List<string>();
        if (suggestion.QuestionNumbers.Count > 0) parts.Add(string.Join(", ", suggestion.QuestionNumbers.Select(number => $"S{number}")));
        if (suggestion.OutcomeCodes.Count > 0) parts.Add(string.Join(", ", suggestion.OutcomeCodes));
        if (suggestion.Rate.HasValue) parts.Add("%" + suggestion.Rate.Value.ToString("0.##", Turkish));
        return parts.Count == 0 ? string.Empty : $"[{string.Join(" · ", parts)}] ";
    }
}
