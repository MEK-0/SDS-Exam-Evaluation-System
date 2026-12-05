// Analiz ve rapor değerlerinin tek yuvarlama kuralını (2 hane, sıfırdan uzağa) tanımlar.
namespace SDS.Application.Analysis;

public static class AnalysisRounding
{
    public static decimal Round(decimal value)
    {
        return decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal? Round(decimal? value)
    {
        return value.HasValue ? Round(value.Value) : null;
    }

    public static decimal Percentage(int count, int total)
    {
        return total == 0 ? 0 : Round(count * 100m / total);
    }
}
