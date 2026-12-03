// Kaynaklardan okunan ders ve çıktı satırlarını ortak kurallarla doğrulayıp ara modele dönüştürür.
using SDS.Domain.Entities;

namespace SDS.Application.Bologna;

public sealed class BolognaCatalogBuilder
{
    private const int MaximumReportedErrors = 20;
    private readonly List<string> errors = [];
    private readonly List<BolognaCourse> courses = [];
    private readonly Dictionary<string, List<BolognaOutcome>> outcomes = new(StringComparer.Ordinal);

    public void AddError(string location, string message)
    {
        if (errors.Count < MaximumReportedErrors) errors.Add($"{location}: {message}");
    }

    public void AddCourse(string location, BolognaCourse course)
    {
        var code = NormalizeCode(course.Code);
        var name = Normalize(course.Name);
        if (code.Length == 0 || code.Length > 32) AddError(location, "Ders kodu boş olamaz ve 32 karakteri aşamaz.");
        else if (outcomes.ContainsKey(code)) AddError(location, $"{code} ders kodu birden fazla kez yer alıyor.");
        if (name.Length == 0 || name.Length > 160) AddError(location, "Ders adı boş olamaz ve 160 karakteri aşamaz.");
        if (course.Semester is < 1 or > 12) AddError(location, "Yarıyıl 1 ile 12 arasında olmalıdır.");
        if (course.Ects is < 0 or > 60) AddError(location, "AKTS 0 ile 60 arasında olmalıdır.");
        if (course.Credit is < 0 or > 60) AddError(location, "Kredi 0 ile 60 arasında olmalıdır.");
        var username = Optional(course.CoordinatorUsername)?.ToLowerInvariant();
        var coordinatorName = Optional(course.CoordinatorName);
        username ??= CoordinatorNames.ResolveUsername(null, coordinatorName);
        if (username?.Length > 64) AddError(location, "Koordinatör kullanıcı adı 64 karakteri aşamaz.");
        if (coordinatorName?.Length > 160) AddError(location, "Koordinatör adı 160 karakteri aşamaz.");
        if (code.Length == 0 || outcomes.ContainsKey(code)) return;
        var list = new List<BolognaOutcome>();
        outcomes[code] = list;
        courses.Add(course with
        {
            Code = code,
            Name = name,
            CoordinatorUsername = username,
            CoordinatorName = coordinatorName,
            BolognaDetailId = Optional(course.BolognaDetailId),
            Outcomes = list
        });
    }

    public int? ReadSemester(string location, decimal? value)
    {
        if (value is null) return null;
        if (value != decimal.Truncate(value.Value)) AddError(location, "Yarıyıl tam sayı olmalıdır.");
        else if (value < 1 || value > 12) AddError(location, "Yarıyıl 1 ile 12 arasında olmalıdır.");
        else return (int)value.Value;
        return null;
    }

    public void AddOutcome(string location, string courseCode, string? code, string? description)
    {
        if (!outcomes.TryGetValue(NormalizeCode(courseCode), out var list))
        {
            AddError(location, $"{courseCode} kodlu ders listede yok.");
            return;
        }
        var text = Normalize(description);
        var outcomeCode = Optional(code) ?? $"D.Ö.Ç.{list.Count + 1}";
        if (text.Length == 0 || text.Length > 2000) AddError(location, "Öğrenme çıktısı açıklaması boş olamaz ve 2000 karakteri aşamaz.");
        if (outcomeCode.Length > 32) AddError(location, "Öğrenme çıktısı kodu 32 karakteri aşamaz.");
        if (list.Any(item => item.Code == outcomeCode)) AddError(location, $"{outcomeCode} çıktı kodu aynı derste tekrar ediyor.");
        else list.Add(new BolognaOutcome(outcomeCode, text));
    }

    public BolognaCatalog Build(DateTime retrievedAt, string? programId, string? departmentName)
    {
        if (courses.Count == 0 && errors.Count == 0) errors.Add("Kaynakta hiç ders bulunamadı.");
        if (errors.Count > 0) throw new ImportValidationException(errors);
        return new BolognaCatalog(retrievedAt, programId, departmentName, courses);
    }

    public static string Normalize(string? value) => string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string NormalizeCode(string? value) => Normalize(value).ToUpperInvariant();

    public static CatalogCourseType? ParseType(string? value)
    {
        var text = Normalize(value);
        if (text.Contains("Zorunlu", StringComparison.OrdinalIgnoreCase)) return CatalogCourseType.Compulsory;
        return text.Contains("Seçmeli", StringComparison.OrdinalIgnoreCase) ? CatalogCourseType.Elective : null;
    }

    public static TermSeason? ParseSeason(string? value)
    {
        var text = Normalize(value);
        if (text.Equals("Güz", StringComparison.OrdinalIgnoreCase)) return TermSeason.Fall;
        return text.Equals("Bahar", StringComparison.OrdinalIgnoreCase) ? TermSeason.Spring : null;
    }

    private static string? Optional(string? value)
    {
        var text = Normalize(value);
        return text.Length == 0 ? null : text;
    }
}
