// Soru metnini boşluk ve büyük/küçük harf farkından bağımsız karşılaştırma anahtarına çevirir.
using System.Globalization;

namespace SDS.Application.QuestionBank;

public static class QuestionTextNormalizer
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words).ToUpper(Turkish);
    }
}
