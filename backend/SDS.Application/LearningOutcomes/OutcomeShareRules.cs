// Sorunun öğrenme çıktıları arasındaki puan paylarını doğrular ve eşit dağılımı hesaplar.
namespace SDS.Application.LearningOutcomes;

public sealed record OutcomeShareEntry(Guid LearningOutcomeId, int QuestionNumber, decimal? SharePercent);
public sealed record OutcomeShareLink(Guid LearningOutcomeId, int QuestionNumber, decimal SharePercent);

public static class OutcomeShareRules
{
    public const decimal Total = 100m;

    public static IReadOnlyList<decimal> SplitEqually(int count)
    {
        if (count <= 0) throw new ArgumentException("Pay dağıtılacak öğrenme çıktısı sayısı pozitif olmalıdır.");
        var share = decimal.Floor(Total * 100m / count) / 100m;
        var shares = Enumerable.Repeat(share, count).ToArray();
        shares[0] = Total - share * (count - 1);
        return shares;
    }

    public static IReadOnlyList<OutcomeShareLink> Resolve(IReadOnlyCollection<OutcomeShareEntry> entries)
    {
        var links = new List<OutcomeShareLink>();
        foreach (var question in entries.GroupBy(item => item.QuestionNumber).OrderBy(item => item.Key))
        {
            var items = question.ToList();
            if (items.Select(item => item.LearningOutcomeId).Distinct().Count() != items.Count)
                throw new ArgumentException($"{question.Key}. soru aynı öğrenme çıktısıyla birden fazla kez ilişkilendirilemez.");
            if (items.Count > 1 && items.Any(item => item.SharePercent is null))
                throw new ArgumentException($"{question.Key}. soru birden fazla öğrenme çıktısıyla ilişkili; her ilişki için puan payı girilmelidir (toplam 100).");
            var resolved = items.Select(item => new OutcomeShareLink(item.LearningOutcomeId, question.Key, item.SharePercent ?? Total)).ToList();
            if (resolved.Any(item => item.SharePercent <= 0 || item.SharePercent > Total || decimal.Round(item.SharePercent, 2) != item.SharePercent))
                throw new ArgumentException($"{question.Key}. sorunun puan payları 0'dan büyük, en fazla 100 ve en çok iki ondalık basamaklı olmalıdır.");
            var sum = resolved.Sum(item => item.SharePercent);
            if (sum != Total)
                throw new ArgumentException($"{question.Key}. sorunun puan payları toplamı 100 olmalıdır (girilen toplam: {sum:0.##}).");
            links.AddRange(resolved);
        }
        return links;
    }
}
