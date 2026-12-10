// İki kitapçığın onaylı soru kâğıtlarını metin benzerliğiyle eşleyerek soru ve şık eşleme önerisi üretir; yapay zekâ kullanmaz.
using System.Globalization;
using SDS.Application.QuestionPapers;

namespace SDS.Application.BookletMapping;

public sealed record TextMatchedPair(int ReferenceNumber, int BookletNumber, decimal QuestionScore, string? ChoiceMap, decimal? ChoiceScore);

public sealed record TextMatchResult(IReadOnlyList<TextMatchedPair> Pairs, IReadOnlyList<int> UnmatchedReferenceNumbers, IReadOnlyList<int> UnmatchedBookletNumbers);

public static class BookletTextMatcher
{
    public const decimal QuestionThreshold = 0.60m;
    public const decimal AmbiguityGap = 0.05m;
    public const decimal ChoiceThreshold = 0.50m;
    private static readonly CultureInfo Turkish = new("tr-TR");

    public static TextMatchResult Match(IReadOnlyList<ApprovedQuestion> reference, IReadOnlyList<ApprovedQuestion> booklet)
    {
        var referenceTokens = reference.ToDictionary(item => item.Number, item => Tokens(Combined(item)));
        var chosen = new List<(ApprovedQuestion Booklet, int ReferenceNumber, decimal Score)>();
        foreach (var question in booklet)
        {
            var tokens = Tokens(Combined(question));
            var ranked = referenceTokens
                .Select(item => (Number: item.Key, Score: Jaccard(tokens, item.Value)))
                .OrderByDescending(item => item.Score)
                .ToList();
            if (ranked.Count == 0 || ranked[0].Score < QuestionThreshold) continue;
            if (ranked.Count > 1 && ranked[0].Score - ranked[1].Score < AmbiguityGap) continue;
            chosen.Add((question, ranked[0].Number, ranked[0].Score));
        }

        var accepted = new List<(ApprovedQuestion Booklet, int ReferenceNumber, decimal Score)>();
        foreach (var group in chosen.GroupBy(item => item.ReferenceNumber))
        {
            var ordered = group.OrderByDescending(item => item.Score).ToList();
            if (ordered.Count > 1 && ordered[0].Score - ordered[1].Score < AmbiguityGap) continue;
            accepted.Add(ordered[0]);
        }

        var referenceByNumber = reference.ToDictionary(item => item.Number);
        var pairs = accepted
            .OrderBy(item => item.ReferenceNumber)
            .Select(item =>
            {
                var (map, score) = MatchChoices(referenceByNumber[item.ReferenceNumber], item.Booklet);
                return new TextMatchedPair(item.ReferenceNumber, item.Booklet.Number, Math.Round(item.Score, 3), map, score);
            })
            .ToList();
        var usedReference = pairs.Select(item => item.ReferenceNumber).ToHashSet();
        var usedBooklet = pairs.Select(item => item.BookletNumber).ToHashSet();
        return new TextMatchResult(
            pairs,
            reference.Select(item => item.Number).Where(number => !usedReference.Contains(number)).OrderBy(number => number).ToList(),
            booklet.Select(item => item.Number).Where(number => !usedBooklet.Contains(number)).OrderBy(number => number).ToList());
    }

    public static (string? Map, decimal? Score) MatchChoices(ApprovedQuestion reference, ApprovedQuestion booklet)
    {
        var referenceOptions = OptionTexts(reference);
        var bookletOptions = OptionTexts(booklet);
        if (referenceOptions is null || bookletOptions is null) return (null, null);
        var cells = new List<(char Booklet, char Reference, decimal Score)>();
        foreach (var from in ChoiceMapping.Letters)
            foreach (var to in ChoiceMapping.Letters)
            {
                var score = OptionScore(bookletOptions[from], referenceOptions[to]);
                if (score > 0) cells.Add((from, to, score));
            }

        var assigned = new Dictionary<char, char>();
        var usedReference = new HashSet<char>();
        var scores = new List<decimal>();
        foreach (var cell in cells.OrderByDescending(item => item.Score))
        {
            if (assigned.ContainsKey(cell.Booklet) || usedReference.Contains(cell.Reference)) continue;
            var rival = cells.Any(other => other != cell
                && other.Score == cell.Score
                && (other.Booklet == cell.Booklet || other.Reference == cell.Reference)
                && !assigned.ContainsKey(other.Booklet)
                && !usedReference.Contains(other.Reference));
            if (rival) return (null, null);
            assigned[cell.Booklet] = cell.Reference;
            usedReference.Add(cell.Reference);
            scores.Add(cell.Score);
        }

        if (assigned.Count != ChoiceMapping.Letters.Length) return (null, null);
        return (ChoiceMapping.Format(assigned), scores.Min());
    }

    public static string FirstChars(string? text, int length)
    {
        var clean = string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= length ? clean : clean[..length].TrimEnd() + "…";
    }

    private static decimal OptionScore(string left, string right)
    {
        if (ExactForm(left) == ExactForm(right)) return 1m;
        var score = Jaccard(Tokens(left), Tokens(right));
        return score >= ChoiceThreshold ? score : 0m;
    }

    private static Dictionary<char, string>? OptionTexts(ApprovedQuestion question)
    {
        var texts = new Dictionary<char, string>();
        foreach (var option in question.Options)
        {
            var label = option.Label.Trim().ToUpperInvariant();
            if (label.Length != 1 || !ChoiceMapping.Letters.Contains(label[0]) || string.IsNullOrWhiteSpace(option.Text)) return null;
            texts[label[0]] = option.Text;
        }

        return texts.Count == ChoiceMapping.Letters.Length ? texts : null;
    }

    private static string Combined(ApprovedQuestion question)
    {
        return question.Text + " " + string.Join(' ', question.Options.Select(option => option.Text));
    }

    private static string ExactForm(string value)
    {
        return string.Join(' ', value.ToLower(Turkish).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static HashSet<string> Tokens(string? value)
    {
        var text = (value ?? string.Empty).ToLower(Turkish);
        var tokens = new HashSet<string>();
        var current = new System.Text.StringBuilder();
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            var decimalSeparator = (character == ',' || character == '.')
                && index > 0 && index < text.Length - 1
                && char.IsDigit(text[index - 1]) && char.IsDigit(text[index + 1]);
            if (char.IsLetterOrDigit(character) || decimalSeparator)
            {
                current.Append(character);
                continue;
            }

            if (current.Length > 0) tokens.Add(current.ToString());
            current.Clear();
        }

        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }

    private static decimal Jaccard(HashSet<string> left, HashSet<string> right)
    {
        if (left.Count == 0 || right.Count == 0) return 0m;
        var intersection = left.Count(right.Contains);
        return (decimal)intersection / (left.Count + right.Count - intersection);
    }
}
