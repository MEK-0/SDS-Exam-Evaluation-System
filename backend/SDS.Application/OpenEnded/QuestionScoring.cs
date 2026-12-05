// Elle puanlanan soruların azami puan dağılımını ve öğrenci toplamını hesaplar.
namespace SDS.Application.OpenEnded;

public sealed record QuestionScoreTotal(decimal Sum, int EnteredCount, int QuestionCount)
{
    public bool IsComplete => QuestionCount > 0 && EnteredCount == QuestionCount;
}

public static class QuestionScoring
{
    public static QuestionScoreTotal Total(IReadOnlyCollection<Guid> questionIds, IReadOnlyDictionary<Guid, decimal> scores)
    {
        var entered = questionIds.Where(scores.ContainsKey).ToList();
        return new QuestionScoreTotal(entered.Sum(id => scores[id]), entered.Count, questionIds.Count);
    }

    public static IReadOnlyList<decimal> DistributeEqually(decimal maximumScore, int questionCount)
    {
        if (maximumScore <= 0 || questionCount <= 0) throw new ArgumentException("Soru sayısı ve maksimum puan pozitif olmalıdır.");
        var share = Math.Floor(maximumScore * 100m / questionCount) / 100m;
        if (share <= 0) throw new ArgumentException("Maksimum puan bu soru sayısına eşit dağıtılamayacak kadar küçük.");
        var points = Enumerable.Repeat(share, questionCount).ToArray();
        points[^1] = maximumScore - share * (questionCount - 1);
        return points;
    }

    public static void EnsureValidMaximums(IReadOnlyList<decimal> points, decimal maximumScore, int questionCount)
    {
        if (points.Count != questionCount) throw new ArgumentException($"{questionCount} sorunun her biri için azami puan girilmelidir.");
        if (points.Any(item => item <= 0)) throw new ArgumentException("Her sorunun azami puanı sıfırdan büyük olmalıdır.");
        if (points.Any(item => decimal.Round(item, 2) != item)) throw new ArgumentException("Soru puanları en fazla iki ondalık basamak içerebilir.");
        if (points.Sum() != maximumScore) throw new ArgumentException($"Soru puanlarının toplamı ({points.Sum():0.##}) maksimum puana ({maximumScore:0.##}) eşit olmalıdır.");
    }
}
