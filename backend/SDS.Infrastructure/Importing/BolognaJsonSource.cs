// Bologna JSON dosyasını ortak ara modele dönüştürür.
using System.Globalization;
using System.Text.Json;
using SDS.Application.Bologna;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Importing;

public sealed class BolognaJsonSource(Stream content, string? programId = null) : IBolognaSource
{
    public LearningOutcomeSource Kind => LearningOutcomeSource.Json;

    public async Task<BolognaCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new ImportValidationException([$"Satır {exception.LineNumber + 1}: Geçerli bir JSON değil."]);
        }
        using (document) return Read(document.RootElement);
    }

    private BolognaCatalog Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("courses", out var courses) || courses.ValueKind != JsonValueKind.Array)
        {
            throw new ImportValidationException(["Dosyada \"courses\" listesi bulunamadı."]);
        }
        var instructors = ReadInstructorNames(root);
        var builder = new BolognaCatalogBuilder();
        var index = 0;
        foreach (var course in courses.EnumerateArray())
        {
            index++;
            ReadCourse(builder, $"{index}. ders", course, instructors);
        }
        return builder.Build(ReadDate(Text(root, "retrievedAt")), programId, Text(root, "department"));
    }

    private static void ReadCourse(BolognaCatalogBuilder builder, string location, JsonElement course, IReadOnlyDictionary<string, string> instructors)
    {
        if (course.ValueKind != JsonValueKind.Object)
        {
            builder.AddError(location, "Ders kaydı nesne olmalıdır.");
            return;
        }
        var code = Text(course, "code") ?? string.Empty;
        var courseLocation = $"{location} ({code})";
        var semester = builder.ReadSemester(courseLocation, Number(builder, courseLocation, course, "semester"));
        var coordinator = Text(course, "coordinatorUsername");
        var coordinatorName = Text(course, "coordinatorName");
        if (string.IsNullOrWhiteSpace(coordinatorName) && coordinator is not null) coordinatorName = instructors.GetValueOrDefault(coordinator);
        builder.AddCourse(courseLocation, new BolognaCourse(
            code,
            Text(course, "name") ?? string.Empty,
            semester,
            BolognaCatalogBuilder.ParseSeason(Text(course, "term")),
            Number(builder, courseLocation, course, "ects"),
            Number(builder, courseLocation, course, "credit"),
            BolognaCatalogBuilder.ParseType(Text(course, "type")),
            coordinator,
            coordinatorName,
            Text(course, "bolognaDetailId"),
            []));
        ReadOutcomes(builder, courseLocation, code, course);
    }

    private static void ReadOutcomes(BolognaCatalogBuilder builder, string location, string code, JsonElement course)
    {
        if (!course.TryGetProperty("learningOutcomes", out var outcomes) || outcomes.ValueKind == JsonValueKind.Null) return;
        if (outcomes.ValueKind != JsonValueKind.Array)
        {
            builder.AddError(location, "\"learningOutcomes\" bir liste olmalıdır.");
            return;
        }
        var index = 0;
        foreach (var outcome in outcomes.EnumerateArray())
        {
            index++;
            var outcomeLocation = $"{location}, {index}. çıktı";
            if (outcome.ValueKind != JsonValueKind.Object) builder.AddError(outcomeLocation, "Çıktı kaydı nesne olmalıdır.");
            else builder.AddOutcome(outcomeLocation, code, Text(outcome, "code"), Text(outcome, "description"));
        }
    }

    private static Dictionary<string, string> ReadInstructorNames(JsonElement root)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty("instructors", out var instructors) || instructors.ValueKind != JsonValueKind.Array) return names;
        foreach (var instructor in instructors.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object))
        {
            var username = Text(instructor, "username");
            var fullName = Text(instructor, "fullName");
            if (username is not null && fullName is not null) names[username] = fullName;
        }
        return names;
    }

    private static string? Text(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static decimal? Number(BolognaCatalogBuilder builder, string location, JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)) return number;
        builder.AddError(location, $"\"{property}\" sayı olmalıdır.");
        return null;
    }

    private static DateTime ReadDate(string? value)
    {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : DateTime.UtcNow;
    }
}
