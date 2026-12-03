// Mevcut katalog ile gelen Bologna verisi arasındaki ders ve çıktı farkını hesaplar.
using System.Globalization;
using SDS.Domain.Entities;

namespace SDS.Application.Bologna;

public sealed record CurrentCatalogCourse(
    string Code,
    string Name,
    int? Semester,
    TermSeason? Season,
    decimal? Ects,
    decimal? Credit,
    CatalogCourseType? Type,
    string? CoordinatorUsername,
    bool IsActive,
    IReadOnlyList<BolognaOutcome> Outcomes);

public static class BolognaDiffCalculator
{
    private const string EmptyOutcomesWarning = "Kaynakta öğrenme çıktısı boş; mevcut çıktılar korunacak.";

    public static IReadOnlyList<BolognaCourseDiff> Calculate(IReadOnlyCollection<CurrentCatalogCourse> current, IReadOnlyCollection<BolognaCourse> incoming)
    {
        if (incoming.Count == 0) throw new ArgumentException("Kaynakta hiç ders bulunamadı.");
        var existing = current.ToDictionary(item => item.Code, StringComparer.Ordinal);
        var result = new List<BolognaCourseDiff>();
        foreach (var course in incoming)
        {
            var difference = existing.TryGetValue(course.Code, out var match) ? Compare(match, course) : Added(course);
            if (difference is not null) result.Add(difference);
        }
        var incomingCodes = incoming.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
        result.AddRange(current
            .Where(item => item.IsActive && !incomingCodes.Contains(item.Code))
            .Select(item => new BolognaCourseDiff(item.Code, item.Name, BolognaChangeKind.Removed, [], [], false, [])));
        return result.OrderBy(item => item.Kind).ThenBy(item => item.Code, StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<BolognaOutcomeChange> CompareOutcomes(IReadOnlyList<BolognaOutcome> current, IReadOnlyList<BolognaOutcome> incoming)
    {
        var oldLeft = current.ToList();
        var newLeft = incoming.ToList();
        foreach (var item in incoming)
        {
            if (oldLeft.Remove(item)) newLeft.Remove(item);
        }
        var changes = new List<BolognaOutcomeChange>();
        Pair(oldLeft, newLeft, changes, (first, second) => first.Description == second.Description);
        Pair(oldLeft, newLeft, changes, (first, second) => first.Code == second.Code);
        changes.AddRange(newLeft.Select(item => new BolognaOutcomeChange(OutcomeChangeKind.Added, null, null, item.Code, item.Description)));
        changes.AddRange(oldLeft.Select(item => new BolognaOutcomeChange(OutcomeChangeKind.Removed, item.Code, item.Description, null, null)));
        return changes;
    }

    private static void Pair(List<BolognaOutcome> oldLeft, List<BolognaOutcome> newLeft, List<BolognaOutcomeChange> changes, Func<BolognaOutcome, BolognaOutcome, bool> same)
    {
        foreach (var item in newLeft.ToList())
        {
            var match = oldLeft.FirstOrDefault(old => same(old, item));
            if (match is null) continue;
            changes.Add(new BolognaOutcomeChange(OutcomeChangeKind.Changed, match.Code, match.Description, item.Code, item.Description));
            oldLeft.Remove(match);
            newLeft.Remove(item);
        }
    }

    private static BolognaCourseDiff Added(BolognaCourse course)
    {
        var outcomes = CompareOutcomes([], course.Outcomes);
        string[] warnings = course.Outcomes.Count == 0 ? ["Kaynakta bu dersin öğrenme çıktısı yok."] : [];
        return new BolognaCourseDiff(course.Code, course.Name, BolognaChangeKind.New, [], outcomes, course.CoordinatorUsername is not null, warnings);
    }

    private static BolognaCourseDiff? Compare(CurrentCatalogCourse current, BolognaCourse incoming)
    {
        var fields = new List<BolognaFieldChange>();
        AddIfChanged(fields, "name", current.Name, incoming.Name);
        AddIfChanged(fields, "semester", Text(current.Semester), Text(incoming.Semester));
        AddIfChanged(fields, "season", current.Season?.ToString(), incoming.Season?.ToString());
        AddIfChanged(fields, "ects", Text(current.Ects), Text(incoming.Ects));
        AddIfChanged(fields, "credit", Text(current.Credit), Text(incoming.Credit));
        AddIfChanged(fields, "type", current.Type?.ToString(), incoming.Type?.ToString());
        var coordinatorChanged = incoming.CoordinatorUsername is not null
            && !string.Equals(current.CoordinatorUsername, incoming.CoordinatorUsername, StringComparison.OrdinalIgnoreCase);
        if (coordinatorChanged) fields.Add(new BolognaFieldChange("coordinator", current.CoordinatorUsername, incoming.CoordinatorUsername));
        if (!current.IsActive) fields.Add(new BolognaFieldChange("isActive", "false", "true"));
        var keepsOutcomes = incoming.Outcomes.Count == 0 && current.Outcomes.Count > 0;
        var outcomes = keepsOutcomes ? [] : CompareOutcomes(current.Outcomes, incoming.Outcomes);
        string[] warnings = keepsOutcomes ? [EmptyOutcomesWarning] : [];
        if (fields.Count == 0 && outcomes.Count == 0 && !keepsOutcomes) return null;
        return new BolognaCourseDiff(current.Code, incoming.Name, BolognaChangeKind.Changed, fields, outcomes, coordinatorChanged, warnings);
    }

    private static void AddIfChanged(List<BolognaFieldChange> fields, string field, string? current, string? incoming)
    {
        if (incoming is not null && current != incoming) fields.Add(new BolognaFieldChange(field, current, incoming));
    }

    private static string? Text(decimal? value) => value?.ToString("0.##", CultureInfo.InvariantCulture);

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);
}
