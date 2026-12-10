// Dönem raporundan yalnızca toplu istatistikleri alır; yapay zekâ isteğini kurar ve dönüşteki öneriyi gerçek verilerle doğrular.
using System.Text.Json;
using SDS.Application.AiSuggestions;
using SDS.Application.ExamCommentary;
using SDS.Application.Imports;
using SDS.Application.Reports;
using SDS.Application.TermAnalysis;
using SDS.Application.TermComparison;

namespace SDS.Infrastructure.Services;

internal sealed record TermComponentFact(string Name, decimal? Weight, decimal? Average);

internal sealed record TermLetterFact(string Letter, int Count);

internal sealed record TermOutcomeFact(string Code, string Description, decimal? SuccessRate, string Status, decimal? PreviousSuccessRate, decimal? Change);

internal sealed record ExamLowOutcomeFact(string Exam, string Code, decimal SuccessRate);

internal sealed record PreviousTermFact(string Term, decimal? WeightedAverage, decimal? SuccessRate, decimal? WeightedAverageChange, decimal? SuccessRateChange);

internal sealed record TermFacts(
    string Course,
    string Term,
    int ParticipatingStudents,
    decimal? WeightedAverage,
    decimal? SuccessRate,
    decimal? PassThreshold,
    decimal OutcomeSuccessThreshold,
    IReadOnlyList<TermComponentFact> Components,
    IReadOnlyList<TermLetterFact> Letters,
    IReadOnlyList<TermOutcomeFact> Outcomes,
    IReadOnlyList<ExamLowOutcomeFact> LowOutcomesByExam,
    PreviousTermFact? Previous);

internal static class TermCommentaryFactsBuilder
{
    public const string SystemInstruction =
        "Sen bir ölçme-değerlendirme uzmanısın. Sana bir dersin bir dönemine ait yalnızca TOPLU istatistikler verilir. "
        + "Yalnızca verilen sayıları kullan; hiçbir sayı, oran ya da ÖÇ kodu uydurma. "
        + "Önce 1-2 paragraflık genel bir dönem değerlendirmesi yaz (summary). Sonra güçlü yönleri (strengths) ve zayıf yönleri (weaknesses) kısa maddeler olarak yaz. "
        + "Ardından 3-5 maddelik iyileştirme önerisi yaz (suggestions). Her madde ilgili ÖÇ kodlarını (outcomeCodes), gerekçe olarak kullandığın oranı "
        + "(rate, yüzde puan olarak, yalnızca verilen bir değerden) ve tek cümlelik önerini (text) içersin; text alanında ÖÇ kodunu ve oranı tekrar yazma. "
        + "Önceki dönem verisi varsa değişimi değerlendir. Yanıt Türkçe olsun.";

    public const string Schema =
        """
        {"type":"object","properties":{"summary":{"type":"string"},"strengths":{"type":"array","items":{"type":"string"}},"weaknesses":{"type":"array","items":{"type":"string"}},"suggestions":{"type":"array","items":{"type":"object","properties":{"outcomeCodes":{"type":"array","items":{"type":"string"}},"rate":{"type":"number"},"text":{"type":"string"}},"required":["outcomeCodes","text"]}}},"required":["summary","strengths","weaknesses","suggestions"]}
        """;

    public static TermFacts Build(
        TermAnalysisResponse term,
        CourseOutcomeReportResponse outcomes,
        IReadOnlyList<(string Exam, AnalysisOutcomeRate Rate)> examOutcomes,
        TermComparisonResponse? comparison,
        Guid courseId)
    {
        var previous = PreviousRow(comparison, courseId);
        var previousByCode = OutcomeRatesByCode(comparison, previous);
        var outcomeFacts = outcomes.Outcomes
            .Select(item =>
            {
                var before = previousByCode.GetValueOrDefault(item.Code);
                var change = item.SuccessRate.HasValue && before.HasValue ? item.SuccessRate.Value - before.Value : (decimal?)null;
                return new TermOutcomeFact(item.Code, item.Description, item.SuccessRate, item.Status, before, change);
            })
            .ToList();
        var low = examOutcomes
            .Where(item => item.Rate.SuccessRate < outcomes.OutcomeSuccessThreshold)
            .Select(item => new ExamLowOutcomeFact(item.Exam, item.Rate.Code, item.Rate.SuccessRate))
            .ToList();
        return new TermFacts(
            $"{outcomes.CourseCode} {outcomes.CourseName}",
            outcomes.TermName,
            term.Summary.ParticipatingStudents,
            term.Summary.WeightedAverage,
            term.Summary.SuccessRate,
            term.Summary.PassThreshold,
            outcomes.OutcomeSuccessThreshold,
            Components(term),
            term.LetterDistribution.Select(item => new TermLetterFact(item.Letter, item.Count)).ToList(),
            outcomeFacts,
            low,
            PreviousFact(term, previous));
    }

    public static AiJsonRequest BuildRequest(TermFacts facts)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var prompt = "Dönemin toplu istatistikleri (JSON). Oranlar yüzdedir:\n" + JsonSerializer.Serialize(facts, options);
        return new AiJsonRequest(SystemInstruction, prompt, Schema);
    }

    private static List<TermComponentFact> Components(TermAnalysisResponse term)
    {
        var facts = (term.Components ?? [])
            .Select(item => new TermComponentFact(ExamTypeCodes.GetDisplayName(item.Component), item.Weight, item.Average))
            .ToList();
        if (term.Groups is null) return facts;
        facts.Add(new TermComponentFact("Vize Grubu", term.Groups.MidtermGroupWeight, AverageOf(term.Students.Select(item => item.MidtermGroupScore))));
        facts.Add(new TermComponentFact("Final Grubu", term.Groups.FinalGroupWeight, AverageOf(term.Students.Select(item => item.FinalGroupScore))));
        return facts;
    }

    private static decimal? AverageOf(IEnumerable<decimal?> scores)
    {
        var values = scores.Where(item => item.HasValue).Select(item => item!.Value).ToList();
        return values.Count == 0 ? null : decimal.Round(values.Average(), 2, MidpointRounding.AwayFromZero);
    }

    private static TermComparisonRow? PreviousRow(TermComparisonResponse? comparison, Guid courseId)
    {
        if (comparison is null) return null;
        var index = comparison.Terms.ToList().FindIndex(item => item.CourseId == courseId);
        if (index <= 0) return null;
        return comparison.Terms.Take(index).LastOrDefault(item => item.HasData && (item.Average.HasValue || item.PassRate.HasValue || item.Outcomes.Count > 0));
    }

    private static Dictionary<string, decimal?> OutcomeRatesByCode(TermComparisonResponse? comparison, TermComparisonRow? previous)
    {
        var rates = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);
        if (comparison is null || previous is null) return rates;
        var codes = comparison.Outcomes.ToDictionary(item => item.OutcomeId, item => item.Code);
        foreach (var value in previous.Outcomes)
        {
            if (codes.TryGetValue(value.OutcomeId, out var code)) rates[code] = value.SuccessRate;
        }
        return rates;
    }

    private static PreviousTermFact? PreviousFact(TermAnalysisResponse term, TermComparisonRow? previous)
    {
        if (previous is null) return null;
        var averageChange = term.Summary.WeightedAverage.HasValue && previous.Average.HasValue ? term.Summary.WeightedAverage.Value - previous.Average.Value : (decimal?)null;
        var rateChange = term.Summary.SuccessRate.HasValue && previous.PassRate.HasValue ? term.Summary.SuccessRate.Value - previous.PassRate.Value : (decimal?)null;
        return new PreviousTermFact(previous.TermName, previous.Average, previous.PassRate, averageChange, rateChange);
    }
}

internal sealed record AnalysisOutcomeRate(string Code, decimal SuccessRate);

internal static class TermCommentaryValidator
{
    public static List<CommentarySuggestion> Validate(IReadOnlyList<ReturnedSuggestion> returned, TermFacts facts)
    {
        var outcomes = facts.Outcomes.GroupBy(item => item.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(item => item.Key, item => item.First(), StringComparer.OrdinalIgnoreCase);
        var accepted = new List<CommentarySuggestion>();
        foreach (var item in returned)
        {
            var text = item.Text?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            var codes = (item.OutcomeCodes ?? []).Select(code => code.Trim()).Where(code => code.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (codes.Any(code => !outcomes.ContainsKey(code))) continue;
            var referenced = codes.Select(code => outcomes[code]).ToList();
            var canonical = referenced.Select(outcome => outcome.Code).ToList();
            var rate = CheckedRate(item.Rate, referenced, facts);
            accepted.Add(new CommentarySuggestion([], canonical, rate, CommentaryValidator.Limit(text)));
            if (accepted.Count == CommentaryValidator.MaximumSuggestions) break;
        }
        return accepted;
    }

    private static decimal? CheckedRate(decimal? rate, IReadOnlyList<TermOutcomeFact> referenced, TermFacts facts)
    {
        var allowed = new List<decimal>();
        foreach (var outcome in referenced)
        {
            AddIfPresent(allowed, outcome.SuccessRate, outcome.PreviousSuccessRate);
            if (outcome.Change.HasValue) allowed.Add(Math.Abs(outcome.Change.Value));
            allowed.AddRange(facts.LowOutcomesByExam.Where(low => string.Equals(low.Code, outcome.Code, StringComparison.OrdinalIgnoreCase)).Select(low => low.SuccessRate));
        }
        if (referenced.Count == 0)
        {
            AddIfPresent(allowed, facts.SuccessRate, facts.WeightedAverage);
            if (facts.Previous is not null)
            {
                AddIfPresent(allowed, facts.Previous.SuccessRate, facts.Previous.WeightedAverage);
                if (facts.Previous.SuccessRateChange.HasValue) allowed.Add(Math.Abs(facts.Previous.SuccessRateChange.Value));
                if (facts.Previous.WeightedAverageChange.HasValue) allowed.Add(Math.Abs(facts.Previous.WeightedAverageChange.Value));
            }
            allowed.AddRange(facts.Components.Where(item => item.Average.HasValue).Select(item => item.Average!.Value));
        }
        var fallback = referenced.Count == 1 ? referenced[0].SuccessRate : null;
        return CommentaryWorkflow.CheckedRate(rate, allowed, fallback);
    }

    private static void AddIfPresent(List<decimal> target, params decimal?[] values)
    {
        foreach (var value in values)
        {
            if (value.HasValue) target.Add(value.Value);
        }
    }
}
