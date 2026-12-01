// Dönemleri akademik yıl adı ve güz/bahar sırasına göre karşılaştırmak için ortak sıralama anahtarını sağlar.
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal static class TermOrdering
{
    public static (string Year, int Season) Key(Term term) => (term.AcademicYear.Name, (int)term.Season);

    public static int Compare((string Year, int Season) left, (string Year, int Season) right)
    {
        var year = string.CompareOrdinal(left.Year, right.Year);
        return year != 0 ? year : left.Season.CompareTo(right.Season);
    }
}
