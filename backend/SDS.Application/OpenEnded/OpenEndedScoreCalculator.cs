// Açık uçlu ham puanı 100'lük sisteme çevirir ve bonuslu nihai notu 100 ile sınırlar.
namespace SDS.Application.OpenEnded;

public static class OpenEndedScoreCalculator
{
    public static decimal Round(decimal score) => decimal.Round(score, 2, MidpointRounding.AwayFromZero);

    public static decimal Scale(decimal rawScore, decimal maximumScore) => Round(rawScore * 100m / maximumScore);

    public static decimal ApplyBonus(decimal scaledScore, decimal bonus) => Round(Math.Clamp(scaledScore + bonus, 0m, 100m));
}
