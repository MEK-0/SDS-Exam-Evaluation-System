// Soru kâğıdından çıkarılan satırları kurallarla soru, şık, cevap ve puana ayırır; okuyamadığını boş ve gerekçeli bırakır.
using System.Globalization;
using System.Text.RegularExpressions;

namespace SDS.Application.QuestionPapers;

public enum PaperLineProblem
{
    None,
    Equation,
    Graphic,
    Symbol,
    Script,
    AutoNumbering
}

public sealed record PaperLine(string Text, PaperLineProblem Problem = PaperLineProblem.None, bool InTable = false);

public static partial class QuestionPaperTextParser
{
    private const int MaximumQuestionNumber = 200;
    private const int MaximumNumberGap = 5;
    private const string OptionLetters = "ABCDE";

    public static QuestionPaperParseResult Parse(IReadOnlyList<PaperLine> source, IReadOnlyList<string> documentWarnings)
    {
        var lines = source.Select(Normalize).Where(item => item.Text.Length > 0 || item.Problem != PaperLineProblem.None).ToList();
        var warnings = documentWarnings.ToList();
        var keyStart = lines.FindIndex(item => KeyHeading(item.Text).Success);
        var body = keyStart < 0 ? lines : lines.Take(keyStart).ToList();
        var key = keyStart < 0 ? new Dictionary<int, List<string?>>() : ReadAnswerKey(lines.Skip(keyStart).ToList(), warnings);
        var blocks = ReadBlocks(body, warnings);
        if (blocks.Count == 0) return QuestionPaperParseResult.Failed("Dosyada numaralı soru bulunamadı.", warnings.Distinct().ToList());
        foreach (var number in key.Keys.Where(number => !blocks.ContainsKey(number)).OrderBy(number => number))
        {
            warnings.Add($"Cevap anahtarında {number} numaralı soru var ancak soru metinde bulunamadı.");
        }

        var typicalOptionCount = blocks.Values
            .Where(item => item.Options.Count > 0)
            .GroupBy(item => item.Options.Count)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Key)
            .Select(group => group.Key)
            .FirstOrDefault();
        var questions = blocks.Values
            .OrderBy(item => item.Number)
            .Select(item => item.Build(key.GetValueOrDefault(item.Number) ?? [], typicalOptionCount))
            .ToList();
        return new QuestionPaperParseResult(true, null, questions, warnings.Distinct().ToList());
    }

    private static PaperLine Normalize(PaperLine line)
    {
        var text = line.Text.Replace("\t", "   ").Replace(' ', ' ').Trim().Normalize();
        var broken = text.Any(character => character == '�'
            || char.IsControl(character)
            || char.GetUnicodeCategory(character) == UnicodeCategory.PrivateUse);
        return line with { Text = text, Problem = broken && line.Problem == PaperLineProblem.None ? PaperLineProblem.Symbol : line.Problem };
    }

    private static Dictionary<int, QuestionBlock> ReadBlocks(IReadOnlyList<PaperLine> lines, List<string> warnings)
    {
        var questionDelimiter = PreferredDelimiter(lines, QuestionStart(), "number");
        var optionDelimiter = PreferredDelimiter(lines, OptionStart(), "label");
        var blocks = new Dictionary<int, QuestionBlock>();
        QuestionBlock? current = null;
        var last = 0;
        foreach (var line in lines)
        {
            var question = QuestionStart().Match(line.Text);
            if (question.Success && question.Groups["delimiter"].Value == questionDelimiter && line.Problem != PaperLineProblem.AutoNumbering)
            {
                var number = int.Parse(question.Groups["number"].Value, CultureInfo.InvariantCulture);
                if (number > last && number <= last + MaximumNumberGap && number <= MaximumQuestionNumber)
                {
                    for (var missing = last + 1; missing < number; missing++) blocks[missing] = QuestionBlock.Missing(missing);
                    current = new QuestionBlock(number);
                    blocks[number] = current;
                    last = number;
                    current.AddText(line with { Text = question.Groups["rest"].Value });
                    continue;
                }

                if (number >= 1 && number <= last)
                {
                    blocks[number].Poison("Soru numarası birden fazla kez geçiyor; hangi metnin doğru olduğu belirlenemedi.");
                    current?.Poison("Sorunun içinde sıra dışı numaralı bir satır var; soru güvenle ayrılamadı.");
                    current = null;
                    warnings.Add($"{number} numarası birden fazla kez geçiyor; sonraki satırların bir kısmı okunmadı.");
                    continue;
                }

                warnings.Add($"{number} numarası sırayla uyuşmadığı için yeni soru sayılmadı.");
            }

            if (current is null) continue;
            var option = OptionStart().Match(line.Text);
            if (option.Success && option.Groups["delimiter"].Value == optionDelimiter && line.Problem != PaperLineProblem.AutoNumbering)
            {
                foreach (var (label, text) in SplitInlineOptions(option.Groups["label"].Value[0], option.Groups["rest"].Value, optionDelimiter))
                {
                    current.AddOption(label, line with { Text = text });
                }

                continue;
            }

            var answer = AnswerLine().Match(line.Text);
            if (answer.Success)
            {
                current.AddAnswer(ReadLetter(answer.Groups["value"].Value, line.Problem));
                continue;
            }

            current.AddContinuation(line);
        }

        return blocks;
    }

    private static string PreferredDelimiter(IReadOnlyList<PaperLine> lines, Regex pattern, string group)
    {
        var counts = lines
            .Select(item => pattern.Match(item.Text))
            .Where(match => match.Success)
            .GroupBy(match => match.Groups["delimiter"].Value)
            .ToDictionary(item => item.Key, item => item.Select(match => match.Groups[group].Value).Distinct().Count());
        return counts.GetValueOrDefault(".") > counts.GetValueOrDefault(")") ? "." : ")";
    }

    private static IEnumerable<(char Label, string Text)> SplitInlineOptions(char label, string rest, string delimiter)
    {
        var current = label;
        var remaining = rest;
        while (current < 'E')
        {
            var next = (char)(current + 1);
            var match = Regex.Match(remaining, $@"(^|\s){next}{Regex.Escape(delimiter)}(\s|$)");
            if (!match.Success) break;
            yield return (current, remaining[..match.Index].Trim());
            remaining = remaining[(match.Index + match.Length)..].Trim();
            current = next;
        }

        yield return (current, remaining.Trim());
    }

    private static Dictionary<int, List<string?>> ReadAnswerKey(IReadOnlyList<PaperLine> lines, List<string> warnings)
    {
        var key = new Dictionary<int, List<string?>>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var text = index == 0 ? KeyHeading(line.Text).Groups["rest"].Value.Trim() : line.Text;
            if (text.Length == 0) continue;
            var entries = KeyEntry().Matches(text);
            if (entries.Count == 0 || text[..entries[0].Index].Trim().Length > 0)
            {
                warnings.Add("Cevap anahtarı bölümünde okunamayan satır var.");
            }

            for (var position = 0; position < entries.Count; position++)
            {
                var number = int.Parse(entries[position].Groups["number"].Value, CultureInfo.InvariantCulture);
                var start = entries[position].Index + entries[position].Length;
                var end = position + 1 < entries.Count ? entries[position + 1].Index : text.Length;
                var value = text[start..end].Trim(' ', ',', ';', '|');
                if (!key.TryGetValue(number, out var values)) key[number] = values = [];
                values.Add(ReadLetter(value, line.Problem));
            }
        }

        return key;
    }

    private static string? ReadLetter(string value, PaperLineProblem problem)
    {
        var trimmed = value.Trim().TrimEnd(')', '.');
        if (problem is not (PaperLineProblem.None or PaperLineProblem.Graphic) || trimmed.Length != 1) return null;
        var letter = char.ToUpperInvariant(trimmed[0]);
        return OptionLetters.Contains(letter) ? letter.ToString() : null;
    }

    private static Match KeyHeading(string text)
    {
        var normalized = text.ToUpper(CultureInfo.GetCultureInfo("tr-TR")).Replace('İ', 'I');
        var match = KeyHeadingPattern().Match(normalized);
        if (!match.Success || !match.Groups["rest"].Success) return match;
        var restStart = match.Groups["rest"].Index;
        return KeyHeadingPattern().Match(normalized[..restStart] + text[restStart..]);
    }

    private static string? ProblemReason(PaperLineProblem problem) => problem switch
    {
        PaperLineProblem.Equation => "Denklem okunamadı.",
        PaperLineProblem.Graphic => "Görsel okunamadı.",
        PaperLineProblem.Symbol => "Okunamayan karakter var.",
        PaperLineProblem.Script => "Üst ya da alt simge okunamadı.",
        PaperLineProblem.AutoNumbering => "Otomatik numaralandırmalı satır okunamadı.",
        _ => null
    };

    [GeneratedRegex(@"^(?<number>\d{1,3})\s*(?<delimiter>[\)\.])(?!\d)\s*(?<rest>.*)$")]
    private static partial Regex QuestionStart();

    [GeneratedRegex(@"^(?<label>[A-E])\s*(?<delimiter>[\)\.])\s*(?<rest>.*)$")]
    private static partial Regex OptionStart();

    [GeneratedRegex(@"^([Dd][Oo][Ğğ][Rr][Uu]\s+)?([Cc][Ee][Vv][Aa][Pp]|[Yy][Aa][Nn][ıIiİ][Tt])\s*:\s*(?<value>.*)$")]
    private static partial Regex AnswerLine();

    [GeneratedRegex(@"^(CEVAP|YANIT)\s+ANAHTARI\s*(:(?<rest>.*))?$")]
    private static partial Regex KeyHeadingPattern();

    [GeneratedRegex(@"(?<![\p{L}\d])(?<number>\d{1,3})(?!\d)\s*[\)\.\-:]?")]
    private static partial Regex KeyEntry();

    [GeneratedRegex(@"\(\s*(?<points>\d{1,4}([.,]\d{1,2})?)\s*[Pp][Uu][Aa][Nn]\s*\)")]
    private static partial Regex PointsPattern();

    [GeneratedRegex(@"^((sayfa|Sayfa|SAYFA)\s*)?\d+(\s*/\s*\d+)?$|^(Başarılar|BAŞARILAR)\b")]
    private static partial Regex FooterLine();

    private sealed class QuestionBlock(int number)
    {
        private readonly List<string> textParts = [];
        private readonly List<string?> answers = [];
        private readonly HashSet<decimal> points = [];
        private readonly Dictionary<string, string> unreadable = new();
        private readonly List<string> notes = [];
        private string? poisonReason;

        public int Number { get; } = number;
        public List<OptionBlock> Options { get; } = [];

        public static QuestionBlock Missing(int number)
        {
            var block = new QuestionBlock(number);
            block.Poison($"{number} numaralı soru metinde bulunamadı.");
            return block;
        }

        public void Poison(string reason) => poisonReason ??= reason;

        public void AddText(PaperLine line)
        {
            var text = ExtractPoints(line.Text);
            var reason = ProblemReason(line.Problem);
            if (line.Problem == PaperLineProblem.Graphic) unreadable["figure"] = "Soru görsel içeriyor; görsel okunamadı.";
            else if (reason is not null) unreadable["text"] = reason;
            if (text.Length > 0) textParts.Add(text);
        }

        public void AddOption(char label, PaperLine line)
        {
            var text = ExtractPoints(line.Text);
            var index = label - 'A';
            var reason = ProblemReason(line.Problem) ?? (text.Length == 0 ? "Şık metni okunamadı." : null);
            if (index < Options.Count)
            {
                unreadable["options"] = "Şık harfleri yineleniyor ya da sırasız.";
                Options[index].Fail("Aynı şık harfi birden fazla kez geçiyor.");
                return;
            }

            while (Options.Count < index)
            {
                var missing = new OptionBlock(OptionLetters[Options.Count]);
                missing.Fail("Şık okunamadı.");
                Options.Add(missing);
            }

            var option = new OptionBlock(label);
            if (reason is not null) option.Fail(reason);
            if (text.Length > 0) option.Parts.Add(text);
            Options.Add(option);
        }

        public void AddAnswer(string? answer) => answers.Add(answer);

        public void AddContinuation(PaperLine line)
        {
            if (line.Problem == PaperLineProblem.AutoNumbering)
            {
                unreadable["options"] = "Otomatik numaralandırmalı satırlar okunamadı.";
                return;
            }

            if (line.Problem == PaperLineProblem.Graphic && line.Text.Length == 0)
            {
                unreadable["figure"] = "Soru görsel içeriyor; görsel okunamadı.";
                return;
            }

            var text = ExtractPoints(line.Text);
            if (FooterLine().IsMatch(text)) return;
            if (answers.Count > 0)
            {
                if (text.Length > 0) notes.Add("Cevap satırından sonraki metin okunmadı.");
                return;
            }

            if (line.InTable && Options.Count == 0)
            {
                unreadable["text"] = "Soru tablo içeriyor; tablo okunamadı.";
                return;
            }

            var reason = ProblemReason(line.Problem);
            if (text.Length == 0 && reason is null) return;
            if (Options.Count == 0)
            {
                if (reason is not null) unreadable["text"] = reason;
                if (text.Length > 0) textParts.Add(text);
                return;
            }

            var option = Options[^1];
            if (reason is not null) option.Fail(reason);
            if (text.Length > 0)
            {
                option.Parts.Add(text);
                notes.Add($"{option.Label} şıkkı birden fazla satırdan birleştirildi; kontrol edin.");
            }
        }

        public ParsedPaperQuestion Build(IReadOnlyList<string?> keyAnswers, int typicalOptionCount)
        {
            if (poisonReason is not null)
            {
                return new ParsedPaperQuestion(Number, null, [], null, null, [new UnreadableField("question", poisonReason)], []);
            }

            var fields = new Dictionary<string, string>(unreadable);
            var text = string.Join(' ', textParts).Trim();
            if (fields.ContainsKey("text") || text.Length == 0)
            {
                text = string.Empty;
                fields.TryAdd("text", "Soru metni okunamadı.");
            }

            var options = new List<ParsedPaperOption>();
            foreach (var option in Options)
            {
                var optionText = string.Join(' ', option.Parts).Trim();
                var failed = option.Failure is not null || optionText.Length == 0;
                if (failed) fields[$"option:{option.Label}"] = option.Failure ?? "Şık metni okunamadı.";
                options.Add(new ParsedPaperOption(option.Label.ToString(), failed ? null : optionText));
            }

            if (options.Count == 0) fields.TryAdd("options", "Şık bulunamadı (açık uçlu soruysa beklenen durumdur).");
            else if (options.Count < typicalOptionCount) fields.TryAdd("options", $"Diğer sorularda {typicalOptionCount} şık var; bu soruda {options.Count} şık okundu.");

            var answer = ResolveAnswer(answers.Concat(keyAnswers).ToList(), options.Count, fields);
            decimal? score = points.Count == 1 ? points.Single() : null;
            if (points.Count == 0) fields["points"] = "Puan bilgisi okunamadı.";
            if (points.Count > 1) fields["points"] = "Çelişen puan bilgisi var.";
            return new ParsedPaperQuestion(
                Number,
                text.Length == 0 ? null : text,
                options,
                answer,
                score,
                fields.Select(item => new UnreadableField(item.Key, item.Value)).ToList(),
                notes.Distinct().ToList());
        }

        private static string? ResolveAnswer(IReadOnlyList<string?> candidates, int optionCount, Dictionary<string, string> fields)
        {
            if (candidates.Count == 0)
            {
                fields["answer"] = "Cevap bulunamadı.";
                return null;
            }

            var distinct = candidates.Where(item => item is not null).Distinct().ToList();
            if (distinct.Count > 1)
            {
                fields["answer"] = $"Çelişen cevap: {string.Join(" / ", distinct)}.";
                return null;
            }

            if (distinct.Count == 0 || candidates.Any(item => item is null))
            {
                fields["answer"] = "Cevap okunamadı.";
                return null;
            }

            var answer = distinct[0]!;
            if (optionCount > 0 && answer[0] - 'A' >= optionCount)
            {
                fields["answer"] = $"Cevap {answer} okunan şıklar arasında yok.";
                return null;
            }

            return answer;
        }

        private string ExtractPoints(string text)
        {
            foreach (Match match in PointsPattern().Matches(text))
            {
                points.Add(decimal.Parse(match.Groups["points"].Value.Replace(',', '.'), CultureInfo.InvariantCulture));
            }

            return PointsPattern().Replace(text, string.Empty).Trim();
        }
    }

    private sealed class OptionBlock(char label)
    {
        public char Label { get; } = label;
        public List<string> Parts { get; } = [];
        public string? Failure { get; private set; }

        public void Fail(string reason) => Failure ??= reason;
    }
}
