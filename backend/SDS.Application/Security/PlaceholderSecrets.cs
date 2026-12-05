// Örnek yapılandırmalarda yayımlanmış yer tutucu gizli değerleri tanır.
namespace SDS.Application.Security;

public static class PlaceholderSecrets
{
    private static readonly string[] Markers = ["degistirilmeli", "yer-tutucu"];

    private static readonly HashSet<string> Published = new(StringComparer.OrdinalIgnoreCase)
    {
        "yerel_gelistirme_sifresi",
        "yerel-gelistirme-icin-en-az-32-karakterlik-anahtar",
        "<en-az-32-karakterlik-yerel-anahtar>"
    };

    public static bool IsPlaceholder(string value)
    {
        var trimmed = value.Trim();
        return Published.Contains(trimmed) || Markers.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
