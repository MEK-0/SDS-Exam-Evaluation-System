// Bologna verisi için önizleme üretir ve onaylanan farkları kataloğa yeni sürümlerle uygular.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Bologna;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class BolognaImportService(
    SdsDbContext dbContext,
    ICurrentUser currentUser,
    IAccessPolicy accessPolicy,
    IAuditLog auditLog,
    ILiveBolognaSource liveSource,
    BolognaOptions options) : IBolognaImportService
{
    public async Task<BolognaPreviewResponse> PreviewFromBolognaAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var department = await RequireDepartmentAsync(departmentId, cancellationToken);
        if (!IsProgramDepartment(department.Name)) throw new ArgumentException("Bu bölüm için Bologna program tanımı yok; dosyadan içe aktarın.");
        try
        {
            var catalog = await liveSource.ReadAsync(cancellationToken);
            AddSnapshot(departmentId, catalog);
            return await CreatePreviewAsync(department, catalog, liveSource.Kind, null, cancellationToken);
        }
        catch (BolognaUnavailableException exception)
        {
            var snapshot = await LoadSnapshotAsync(departmentId, cancellationToken)
                ?? throw new BolognaUnavailableException($"{exception.Message} Kayıtlı bir kopya da bulunmuyor.");
            return await CreatePreviewAsync(department, snapshot, LearningOutcomeSource.Snapshot, exception.Message, cancellationToken);
        }
    }

    public async Task<BolognaPreviewResponse> PreviewFromFileAsync(Guid departmentId, Stream content, string fileName, CancellationToken cancellationToken)
    {
        var department = await RequireDepartmentAsync(departmentId, cancellationToken);
        IBolognaSource source = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".json" => new BolognaJsonSource(content),
            ".xlsx" => new BolognaExcelSource(content),
            _ => throw new ArgumentException("Yalnızca .json veya .xlsx dosyası yüklenebilir.")
        };
        var catalog = await source.ReadAsync(cancellationToken);
        return await CreatePreviewAsync(department, catalog, source.Kind, null, cancellationToken);
    }

    public async Task<ApplyBolognaResponse> ApplyAsync(Guid departmentId, ApplyBolognaRequest request, CancellationToken cancellationToken)
    {
        await RequireDepartmentAsync(departmentId, cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var preview = await dbContext.BolognaPreviews.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.PreviewId && item.DepartmentId == departmentId, cancellationToken)
            ?? throw new KeyNotFoundException("Önizleme bulunamadı; yeniden önizleme alın.");
        var current = await LoadCurrentAsync(departmentId, cancellationToken);
        if (Fingerprint(current) != preview.CatalogFingerprint) throw new InvalidOperationException("Katalog önizlemeden sonra değişti; önizlemeyi yenileyin.");
        var catalog = Deserialize(preview.Content);
        var differences = BolognaDiffCalculator.Calculate(current.Select(item => item.State).ToList(), catalog.Courses)
            .ToDictionary(item => item.Code, StringComparer.Ordinal);
        var codes = request.CourseCodes.Select(BolognaCatalogBuilder.NormalizeCode).Distinct().ToList();
        if (codes.Count == 0) throw new ArgumentException("Uygulanacak en az bir ders seçmelisiniz.");
        if (codes.Any(code => !differences.ContainsKey(code))) throw new ArgumentException("Seçilen derslerden biri önizlemedeki farklar arasında yok.");
        var selected = codes.Select(code => differences[code]).ToList();
        var result = await ApplySelectionAsync(departmentId, preview.Source, catalog, selected, cancellationToken);
        var summary = $"Source={preview.Source}; New={result.NewCourses}; Updated={result.UpdatedCourses}; "
            + $"Deactivated={result.DeactivatedCourses}; Versions={result.NewOutcomeVersions}; Codes={string.Join(",", codes)}";
        await auditLog.WriteAsync(AuditActions.BolognaImportApplied, "Department", departmentId, null, summary, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public byte[] CreateTemplate() => BolognaExcelSource.CreateTemplate();

    private async Task<ApplyBolognaResponse> ApplySelectionAsync(
        Guid departmentId,
        LearningOutcomeSource source,
        BolognaCatalog catalog,
        IReadOnlyCollection<BolognaCourseDiff> selected,
        CancellationToken cancellationToken)
    {
        var incoming = catalog.Courses.ToDictionary(item => item.Code, StringComparer.Ordinal);
        var existing = await dbContext.CatalogCourses.Where(item => item.DepartmentId == departmentId).ToListAsync(cancellationToken);
        var usernames = catalog.Courses.Select(item => item.CoordinatorUsername).Where(item => item is not null).Distinct().ToList();
        var users = await dbContext.Users.AsNoTracking()
            .Where(item => item.IsActive && usernames.Contains(item.Username))
            .ToDictionaryAsync(item => item.Username, item => item.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var now = DateTime.UtcNow;
        int created = 0, updated = 0, deactivated = 0, versions = 0;
        foreach (var difference in selected)
        {
            var course = existing.SingleOrDefault(item => item.Code == difference.Code);
            if (difference.Kind == BolognaChangeKind.Removed)
            {
                course!.IsActive = false;
                course.UpdatedAt = now;
                deactivated++;
                continue;
            }
            var data = incoming[difference.Code];
            if (course is null)
            {
                course = new CatalogCourse { Id = Guid.NewGuid(), DepartmentId = departmentId, Code = data.Code, CreatedAt = now };
                dbContext.CatalogCourses.Add(course);
                created++;
            }
            else
            {
                updated++;
            }
            Copy(data, course, catalog.ProgramId, users);
            course.UpdatedAt = now;
            if (difference.OutcomeChanges.Count == 0 || data.Outcomes.Count == 0) continue;
            var drafts = data.Outcomes.Select((item, index) => new OutcomeDraft(item.Code, item.Description, index + 1)).ToList();
            await CatalogLinker.AddVersionAsync(dbContext, course.Id, drafts, source, currentUser.Get().Id, cancellationToken);
            versions++;
        }
        return new ApplyBolognaResponse(created, updated, deactivated, versions);
    }

    internal static void Copy(BolognaCourse data, CatalogCourse course, string? programId, IReadOnlyDictionary<string, Guid> users)
    {
        course.Name = data.Name;
        course.Semester = data.Semester ?? course.Semester;
        course.Season = data.Season ?? course.Season;
        course.Ects = data.Ects ?? course.Ects;
        course.Credit = data.Credit ?? course.Credit;
        course.Type = data.Type ?? course.Type;
        course.BolognaDetailId = data.BolognaDetailId ?? course.BolognaDetailId;
        course.ProgramId = programId ?? course.ProgramId;
        course.IsActive = true;
        if (data.CoordinatorUsername is null) return;
        course.CoordinatorUsername = data.CoordinatorUsername;
        course.CoordinatorName = data.CoordinatorName ?? course.CoordinatorName;
        course.CoordinatorUserId = users.TryGetValue(data.CoordinatorUsername, out var userId) ? userId : null;
    }

    private async Task<Department> RequireDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanCreateCourseAsync(departmentId, cancellationToken)) throw new UnauthorizedAccessException("Bu bölümde Bologna içe aktarma yetkiniz yok.");
        return await dbContext.Departments.AsNoTracking().SingleAsync(item => item.Id == departmentId, cancellationToken);
    }

    private bool IsProgramDepartment(string name) => string.Equals(name.Trim(), options.DepartmentName.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task<BolognaPreviewResponse> CreatePreviewAsync(
        Department department,
        BolognaCatalog catalog,
        LearningOutcomeSource source,
        string? fallbackReason,
        CancellationToken cancellationToken)
    {
        var current = await LoadCurrentAsync(department.Id, cancellationToken);
        var differences = BolognaDiffCalculator.Calculate(current.Select(item => item.State).ToList(), catalog.Courses);
        var preview = new BolognaPreview
        {
            Id = Guid.NewGuid(),
            DepartmentId = department.Id,
            Source = source,
            RetrievedAt = catalog.RetrievedAt,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = currentUser.Get().Id,
            Content = JsonSerializer.Serialize(catalog),
            CatalogFingerprint = Fingerprint(current)
        };
        dbContext.BolognaPreviews.Add(preview);
        await dbContext.SaveChangesAsync(cancellationToken);
        var warnings = new List<string>();
        if (catalog.DepartmentName is not null && !string.Equals(catalog.DepartmentName.Trim(), department.Name.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add($"Kaynaktaki bölüm adı ({catalog.DepartmentName}) seçilen bölümden farklı.");
        }
        var changedOrNew = differences.Count(item => item.Kind != BolognaChangeKind.Removed);
        var missingCoordinators = await FindMissingCoordinatorsAsync(catalog, cancellationToken);
        return new BolognaPreviewResponse(
            preview.Id,
            department.Id,
            source,
            catalog.RetrievedAt,
            fallbackReason,
            catalog.Courses.Count,
            catalog.Courses.Count - changedOrNew,
            differences,
            warnings,
            missingCoordinators);
    }

    private async Task<IReadOnlyList<MissingCoordinatorResponse>> FindMissingCoordinatorsAsync(BolognaCatalog catalog, CancellationToken cancellationToken)
    {
        var coordinators = CoordinatorRoster.Group(catalog.Courses.Select(item => new CoordinatorSource(item.Code, item.CoordinatorUsername, item.CoordinatorName)));
        var usernames = coordinators.Select(item => item.Username).ToList();
        var existing = await dbContext.Users.AsNoTracking()
            .Where(item => usernames.Contains(item.Username))
            .Select(item => item.Username)
            .ToListAsync(cancellationToken);
        return coordinators.Where(item => !existing.Contains(item.Username)).ToList();
    }

    private void AddSnapshot(Guid departmentId, BolognaCatalog catalog)
    {
        dbContext.BolognaSnapshots.Add(new BolognaSnapshot
        {
            Id = Guid.NewGuid(),
            DepartmentId = departmentId,
            RetrievedAt = catalog.RetrievedAt,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = currentUser.Get().Id,
            Content = JsonSerializer.Serialize(catalog)
        });
    }

    private async Task<BolognaCatalog?> LoadSnapshotAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var content = await dbContext.BolognaSnapshots.AsNoTracking()
            .Where(item => item.DepartmentId == departmentId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => item.Content)
            .FirstOrDefaultAsync(cancellationToken);
        if (content is not null) return Deserialize(content);
        if (string.IsNullOrWhiteSpace(options.SnapshotPath) || !File.Exists(options.SnapshotPath)) return null;
        await using var stream = File.OpenRead(options.SnapshotPath);
        var catalog = await new BolognaJsonSource(stream, options.ProgramId).ReadAsync(cancellationToken);
        AddSnapshot(departmentId, catalog);
        return catalog;
    }

    private async Task<List<CurrentEntry>> LoadCurrentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var courses = await dbContext.CatalogCourses.AsNoTracking()
            .Where(item => item.DepartmentId == departmentId)
            .Include(item => item.OutcomeSetVersions)
            .ThenInclude(item => item.Outcomes)
            .ToListAsync(cancellationToken);
        return courses.OrderBy(item => item.Code, StringComparer.Ordinal).Select(ToEntry).ToList();
    }

    private static CurrentEntry ToEntry(CatalogCourse course)
    {
        var version = CatalogLinker.SelectCurrent(course.OutcomeSetVersions.ToList());
        var outcomes = version?.Outcomes
            .OrderBy(item => item.DisplayOrder)
            .Select(item => new BolognaOutcome(item.Code, item.Description))
            .ToList() ?? [];
        var state = new CurrentCatalogCourse(
            course.Code,
            course.Name,
            course.Semester,
            course.Season,
            course.Ects,
            course.Credit,
            course.Type,
            course.CoordinatorUsername,
            course.IsActive,
            outcomes);
        return new CurrentEntry(state, version?.Id);
    }

    private static string Fingerprint(IReadOnlyCollection<CurrentEntry> entries)
    {
        var text = new StringBuilder();
        foreach (var (state, versionId) in entries)
        {
            text.AppendJoin('|',
                state.Code,
                state.Name,
                state.Semester?.ToString(CultureInfo.InvariantCulture),
                state.Season?.ToString(),
                state.Ects?.ToString("0.##", CultureInfo.InvariantCulture),
                state.Credit?.ToString("0.##", CultureInfo.InvariantCulture),
                state.Type?.ToString(),
                state.CoordinatorUsername,
                state.IsActive.ToString(),
                versionId?.ToString());
            text.Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static BolognaCatalog Deserialize(string content)
    {
        return JsonSerializer.Deserialize<BolognaCatalog>(content) ?? throw new InvalidOperationException("Kayıtlı Bologna verisi okunamadı.");
    }

    private sealed record CurrentEntry(CurrentCatalogCourse State, Guid? VersionId);
}
