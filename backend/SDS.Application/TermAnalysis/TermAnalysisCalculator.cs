// Dönem puanı için etkin sınavı ve ağırlıklı puanı bütünleme politikasına göre hesaplar.
using SDS.Domain.Entities;

namespace SDS.Application.TermAnalysis;

public static class TermAnalysisCalculator
{
    public static (decimal? Effective, string Label, decimal? Weighted) Calculate(decimal? midterm, decimal? final, decimal? makeUp, decimal midtermWeight = 40, decimal finalWeight = 60, MakeUpPolicy makeUpPolicy = MakeUpPolicy.ReplacesFinal)
    {
        var useMakeUp = makeUp.HasValue && (makeUpPolicy == MakeUpPolicy.ReplacesFinal || !final.HasValue || makeUp.Value > final.Value);
        var effective = useMakeUp ? makeUp : final;
        var label = useMakeUp ? "Bütünleme" : "Final";
        decimal? weighted = midterm.HasValue && effective.HasValue ? decimal.Round(midterm.Value * midtermWeight / 100 + effective.Value * finalWeight / 100, 2, MidpointRounding.AwayFromZero) : null;
        return (effective, effective.HasValue ? label : "-", weighted);
    }
}
