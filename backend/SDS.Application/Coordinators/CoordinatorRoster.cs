// Ders satırlarındaki koordinatör bilgisini kullanıcı adı bazında tek listeye toplar.
using SDS.Application.Bologna;

namespace SDS.Application.Coordinators;

public sealed record CoordinatorSource(string CourseCode, string? Username, string? FullName);

public static class CoordinatorRoster
{
    public static IReadOnlyList<MissingCoordinatorResponse> Group(IEnumerable<CoordinatorSource> sources)
    {
        return sources
            .Select(item => (item.CourseCode, item.FullName, Username: CoordinatorNames.ResolveUsername(item.Username, item.FullName)))
            .Where(item => item.Username is not null)
            .GroupBy(item => item.Username!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new MissingCoordinatorResponse(
                group.Key,
                CoordinatorNames.DisplayNameFor(group.Select(item => item.FullName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)), group.Key),
                group.Select(item => item.CourseCode).OrderBy(code => code, StringComparer.Ordinal).ToList()))
            .ToList();
    }
}
