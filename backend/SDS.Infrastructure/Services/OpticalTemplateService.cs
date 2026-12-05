// Optik şablonları ve değişmez sürümlerini yönetir; sınavlara şablon sürümü bağlar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Exams;
using SDS.Application.OpticalTemplates;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class OpticalTemplateService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IAuditLog auditLog) : IOpticalTemplateService
{
    public async Task<IReadOnlyCollection<OpticalTemplateResponse>> GetAllAsync(CancellationToken cancellationToken)
    {
        var visibleFaculties = await GetVisibleFacultyIdsAsync(cancellationToken);
        var deanFaculties = currentUser.Get().Id.HasValue
            ? (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds.ToList()
            : [];
        return await ListAsync(visibleFaculties, deanFaculties.Count > 0 ? deanFaculties : visibleFaculties, cancellationToken);
    }

    public async Task<IReadOnlyCollection<OpticalTemplateResponse>?> GetForCourseAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var facultyId = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => (Guid?)item.Department.FacultyId).SingleOrDefaultAsync(cancellationToken);
        return facultyId is null ? null : await ListAsync([facultyId.Value], [facultyId.Value], cancellationToken);
    }

    private async Task<IReadOnlyCollection<OpticalTemplateResponse>> ListAsync(
        IReadOnlyCollection<Guid> facultyIds,
        IReadOnlyCollection<Guid> contextFacultyIds,
        CancellationToken cancellationToken)
    {
        var templates = await dbContext.OpticalTemplates
            .AsNoTracking()
            .Include(item => item.Versions)
            .Where(item => item.FacultyId == null || facultyIds.Contains(item.FacultyId.Value))
            .ToListAsync(cancellationToken);
        var facultyNames = await LoadFacultyNamesAsync(cancellationToken);
        var facultiesWithOwnDefault = templates.Where(item => item.IsDefault && item.FacultyId.HasValue).Select(item => item.FacultyId!.Value).ToHashSet();
        var usesSystemDefault = contextFacultyIds.Count == 0 || contextFacultyIds.Any(item => !facultiesWithOwnDefault.Contains(item));
        return templates
            .Select(item =>
            {
                var isInContext = item.FacultyId.HasValue ? contextFacultyIds.Contains(item.FacultyId.Value) : usesSystemDefault;
                return ToResponse(item, facultyNames) with { IsDefault = item.IsDefault && isInContext };
            })
            .OrderByDescending(item => item.IsDefault)
            .ThenBy(item => item.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public async Task<IReadOnlyCollection<OpticalTemplateVersionResponse>?> GetVersionsAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var visibleFaculties = await GetVisibleFacultyIdsAsync(cancellationToken);
        var template = await dbContext.OpticalTemplates.AsNoTracking().Include(item => item.Versions).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null || !IsVisible(template, visibleFaculties)) return null;
        var userIds = template.Versions.Where(item => item.CreatedByUserId.HasValue).Select(item => item.CreatedByUserId!.Value).Distinct().ToList();
        var names = await dbContext.Users.AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.DisplayName, cancellationToken);
        return template.Versions.OrderByDescending(item => item.VersionNo).Select(item => ToVersionResponse(item, names)).ToList();
    }

    public async Task<OpticalTemplateResponse> CreateAsync(SaveOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var actorId = await EnsureDeanAsync(cancellationToken);
        ValidateRequest(request);
        var facultyId = await ResolveDeanFacultyAsync(request.FacultyId, cancellationToken);
        var name = request.Name.Trim();
        if (await dbContext.OpticalTemplates.AnyAsync(item => item.Name == name, cancellationToken))
        {
            throw new InvalidOperationException("Bu adla bir optik şablon zaten kayıtlı.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var makeDefault = request.IsDefault
            || !await dbContext.OpticalTemplates.AnyAsync(item => item.IsDefault && (item.FacultyId == null || item.FacultyId == facultyId), cancellationToken);
        if (makeDefault) await ClearDefaultAsync(facultyId, null, cancellationToken);
        var template = new OpticalTemplate
        {
            Id = Guid.NewGuid(),
            Name = name,
            IsDefault = makeDefault,
            FacultyId = facultyId,
            CreatedAt = DateTime.UtcNow
        };
        var version = CreateVersion(template.Id, 1, request, actorId);
        dbContext.OpticalTemplates.Add(template);
        dbContext.OpticalTemplateVersions.Add(version);
        await auditLog.WriteAsync(AuditActions.OpticalTemplateCreated, "OpticalTemplate", template.Id, null, "Version=1", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(template, await LoadFacultyNamesAsync(cancellationToken));
    }

    public async Task<OpticalTemplateResponse?> UpdateAsync(Guid templateId, SaveOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var actorId = await EnsureDeanAsync(cancellationToken);
        ValidateRequest(request);
        var template = await dbContext.OpticalTemplates.Include(item => item.Versions).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null) return null;
        var deanFaculties = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds;
        if (template.FacultyId is null) throw new UnauthorizedAccessException("Sistem varsayılanı şablonlar değiştirilemez. Değiştirmek için şablonu fakültenize kopyalayın.");
        if (!deanFaculties.Contains(template.FacultyId.Value)) return null;
        var name = request.Name.Trim();
        if (await dbContext.OpticalTemplates.AnyAsync(item => item.Id != templateId && item.Name == name, cancellationToken))
        {
            throw new InvalidOperationException("Bu adla bir optik şablon zaten kayıtlı.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (request.IsDefault && !template.IsDefault) await ClearDefaultAsync(template.FacultyId.Value, template.Id, cancellationToken);
        template.Name = name;
        if (request.IsDefault) template.IsDefault = true;
        var nextVersionNo = template.Versions.Max(item => item.VersionNo) + 1;
        var version = CreateVersion(template.Id, nextVersionNo, request, actorId);
        dbContext.OpticalTemplateVersions.Add(version);
        await auditLog.WriteAsync(AuditActions.OpticalTemplateUpdated, "OpticalTemplate", template.Id, $"Version={nextVersionNo - 1}", $"Version={nextVersionNo}", null, cancellationToken, new AuditContext(FacultyId: template.FacultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(template, await LoadFacultyNamesAsync(cancellationToken));
    }

    public async Task<OpticalTemplateResponse?> SetDefaultAsync(Guid templateId, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var template = await dbContext.OpticalTemplates.Include(item => item.Versions).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null || !IsVisible(template, await GetVisibleFacultyIdsAsync(cancellationToken))) return null;
        if (template.FacultyId is null) throw new InvalidOperationException("Sistem şablonunun varsayılan işareti değiştirilemez. Fakültenizde varsayılan yapmak için şablonu fakültenize kopyalayın.");
        var facultyId = template.FacultyId.Value;
        var deanFaculties = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds;
        if (!deanFaculties.Contains(facultyId)) return null;
        var facultyNames = await LoadFacultyNamesAsync(cancellationToken);
        if (template.IsDefault) return ToResponse(template, facultyNames);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ClearDefaultAsync(facultyId, template.Id, cancellationToken);
        template.IsDefault = true;
        await auditLog.WriteAsync(AuditActions.OpticalTemplateDefaultChanged, "OpticalTemplate", template.Id, null, "IsDefault=true", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(template, facultyNames);
    }

    public async Task<OpticalTemplateResponse?> ClearDefaultAsync(Guid templateId, CancellationToken cancellationToken)
    {
        await EnsureDeanAsync(cancellationToken);
        var template = await dbContext.OpticalTemplates.Include(item => item.Versions).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null || !IsVisible(template, await GetVisibleFacultyIdsAsync(cancellationToken))) return null;
        if (template.FacultyId is null) throw new InvalidOperationException("Sistem şablonunun varsayılan işareti değiştirilemez.");
        var facultyId = template.FacultyId.Value;
        var deanFaculties = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds;
        if (!deanFaculties.Contains(facultyId)) return null;
        var facultyNames = await LoadFacultyNamesAsync(cancellationToken);
        if (!template.IsDefault) return ToResponse(template, facultyNames);
        template.IsDefault = false;
        await auditLog.WriteAsync(AuditActions.OpticalTemplateDefaultChanged, "OpticalTemplate", template.Id, "IsDefault=true", "IsDefault=false", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResponse(template, facultyNames);
    }

    public async Task<OpticalTemplateResponse?> CopyAsync(Guid templateId, CopyOpticalTemplateRequest request, CancellationToken cancellationToken)
    {
        var actorId = await EnsureDeanAsync(cancellationToken);
        var source = await dbContext.OpticalTemplates.AsNoTracking().Include(item => item.Versions).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (source is null || !IsVisible(source, await GetVisibleFacultyIdsAsync(cancellationToken))) return null;
        var facultyId = await ResolveDeanFacultyAsync(request.FacultyId, cancellationToken);
        var facultyNames = await LoadFacultyNamesAsync(cancellationToken);
        var name = string.IsNullOrWhiteSpace(request.Name) ? $"{source.Name} ({facultyNames[facultyId]})" : request.Name.Trim();
        if (name.Length > 160) throw new ArgumentException("Şablon adı en fazla 160 karakter olabilir.");
        if (await dbContext.OpticalTemplates.AnyAsync(item => item.Name == name, cancellationToken)) throw new InvalidOperationException("Bu adla bir optik şablon zaten kayıtlı. Kopya için farklı bir ad girin.");
        var current = source.Versions.OrderByDescending(item => item.VersionNo).First();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var copy = new OpticalTemplate { Id = Guid.NewGuid(), Name = name, IsDefault = false, FacultyId = facultyId, CreatedAt = DateTime.UtcNow };
        var versionContent = new SaveOpticalTemplateRequest
        {
            Name = name,
            StudentNumberStart = current.StudentNumberStart,
            StudentNumberLength = current.StudentNumberLength,
            StudentNameStart = current.StudentNameStart,
            StudentNameLength = current.StudentNameLength,
            BookletTypeStart = current.BookletTypeStart,
            BookletTypeLength = current.BookletTypeLength,
            ExamTypeStart = current.ExamTypeStart,
            ExamTypeLength = current.ExamTypeLength,
            AnswersStart = current.AnswersStart,
            AnswersLength = current.AnswersLength,
            BlankMarkChar = current.BlankMarkChar,
            DoubleMarkChar = current.DoubleMarkChar,
            EncodingMode = current.EncodingMode
        };
        dbContext.OpticalTemplates.Add(copy);
        dbContext.OpticalTemplateVersions.Add(CreateVersion(copy.Id, 1, versionContent, actorId));
        await auditLog.WriteAsync(AuditActions.OpticalTemplateCopied, "OpticalTemplate", copy.Id, $"KaynakŞablon={source.Id};Sürüm={current.VersionNo}", "Version=1", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var created = await dbContext.OpticalTemplates.AsNoTracking().Include(item => item.Versions).SingleAsync(item => item.Id == copy.Id, cancellationToken);
        return ToResponse(created, facultyNames);
    }

    public async Task<ExamResponse?> BindToExamAsync(Guid examId, Guid templateId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        if (exam.Status == ExamStatus.Completed) throw new InvalidOperationException("Tamamlanmış sınavın optik şablonu değiştirilemez.");
        var hasStoredOpticalData = await dbContext.ExamImports
            .AnyAsync(item => item.ExamId == examId && (item.OpticalFileName != string.Empty || item.OpticalExamRecords.Any()), cancellationToken);
        if (hasStoredOpticalData) throw new InvalidOperationException("Bu sınava optik dosya yüklenmiş. Şablonu değiştirmek için önce yüklenen optik dosyayı kaldırın.");
        var courseFacultyId = await dbContext.Courses.AsNoTracking().Where(item => item.Id == exam.CourseId).Select(item => item.Department.FacultyId).SingleAsync(cancellationToken);
        var version = await dbContext.OpticalTemplateVersions
            .AsNoTracking()
            .Include(item => item.OpticalTemplate)
            .Where(item => item.OpticalTemplateId == templateId && (item.OpticalTemplate.FacultyId == null || item.OpticalTemplate.FacultyId == courseFacultyId))
            .OrderByDescending(item => item.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);
        if (version is null) throw new KeyNotFoundException("Seçilen optik şablon bulunamadı.");
        var previousVersionId = exam.OpticalTemplateVersionId;
        exam.OpticalTemplateVersionId = version.Id;
        await auditLog.WriteAsync(AuditActions.OpticalTemplateBound, "Exam", examId, $"VersionId={previousVersionId}", $"VersionId={version.Id}", null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return InfrastructureServiceSupport.ToResponse(exam, version);
    }

    private async Task ClearDefaultAsync(Guid facultyId, Guid? exceptTemplateId, CancellationToken cancellationToken)
    {
        var exceptId = exceptTemplateId ?? Guid.Empty;
        var current = await dbContext.OpticalTemplates
            .Where(item => item.IsDefault && item.FacultyId == facultyId && item.Id != exceptId)
            .ToListAsync(cancellationToken);
        if (current.Count == 0) return;
        foreach (var item in current) item.IsDefault = false;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyCollection<Guid>> GetVisibleFacultyIdsAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (!userId.HasValue) return [];
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var faculties = new HashSet<Guid>(scope.DeanFacultyIds);
        var headDepartments = scope.HeadDepartmentIds.ToList();
        var headFaculties = await dbContext.Departments.AsNoTracking().Where(item => headDepartments.Contains(item.Id)).Select(item => item.FacultyId).ToListAsync(cancellationToken);
        faculties.UnionWith(headFaculties);
        var ownFaculty = await dbContext.Users.AsNoTracking().Where(item => item.Id == userId.Value && item.Department != null).Select(item => item.Department!.FacultyId).ToListAsync(cancellationToken);
        faculties.UnionWith(ownFaculty);
        var courseFaculties = await dbContext.CourseStaff.AsNoTracking().Where(item => item.UserId == userId.Value).Select(item => item.Course.Department.FacultyId).Distinct().ToListAsync(cancellationToken);
        faculties.UnionWith(courseFaculties);
        return faculties.ToList();
    }

    private async Task<Guid> ResolveDeanFacultyAsync(Guid? facultyId, CancellationToken cancellationToken)
    {
        var deanFaculties = (await accessPolicy.GetManagementScopeAsync(cancellationToken)).DeanFacultyIds.ToList();
        if (facultyId.HasValue)
        {
            if (!deanFaculties.Contains(facultyId.Value)) throw new UnauthorizedAccessException("Bu fakülte için şablon yönetme yetkiniz yok.");
            return facultyId.Value;
        }
        if (deanFaculties.Count == 0) throw new UnauthorizedAccessException("Bu işlem için Dekanlık yetkisi gerekir.");
        if (deanFaculties.Count > 1) throw new ArgumentException("Birden fazla fakültede Dekanlık yetkiniz var; şablon için fakülteyi belirtin.");
        return deanFaculties[0];
    }

    private async Task<Dictionary<Guid, string>> LoadFacultyNamesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Faculties.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
    }

    private static bool IsVisible(OpticalTemplate template, IReadOnlyCollection<Guid> visibleFaculties)
    {
        return template.FacultyId is null || visibleFaculties.Contains(template.FacultyId.Value);
    }

    private async Task<Guid> EnsureDeanAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (!userId.HasValue || !await accessPolicy.HasDeanScopeAsync(cancellationToken)) throw new UnauthorizedAccessException("Bu işlem için Dekanlık yetkisi gerekir.");
        return userId.Value;
    }

    private static OpticalTemplateVersion CreateVersion(Guid templateId, int versionNo, SaveOpticalTemplateRequest request, Guid actorId)
    {
        return new OpticalTemplateVersion
        {
            Id = Guid.NewGuid(),
            OpticalTemplateId = templateId,
            VersionNo = versionNo,
            StudentNumberStart = request.StudentNumberStart,
            StudentNumberLength = request.StudentNumberLength,
            StudentNameStart = request.StudentNameStart,
            StudentNameLength = request.StudentNameLength,
            BookletTypeStart = request.BookletTypeStart,
            BookletTypeLength = request.BookletTypeLength,
            ExamTypeStart = request.ExamTypeStart,
            ExamTypeLength = request.ExamTypeLength,
            AnswersStart = request.AnswersStart,
            AnswersLength = request.AnswersLength,
            BlankMarkChar = request.BlankMarkChar,
            DoubleMarkChar = request.DoubleMarkChar,
            EncodingMode = request.EncodingMode,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = actorId
        };
    }

    private static void ValidateRequest(SaveOpticalTemplateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) throw new ArgumentException("Şablon adı boş olamaz.");
        if (request.Name.Trim().Length > 160) throw new ArgumentException("Şablon adı en fazla 160 karakter olabilir.");
        if (!Enum.IsDefined(request.EncodingMode)) throw new ArgumentException("Geçersiz dosya kodlaması.");
        if (request.StudentNameStart.HasValue != request.StudentNameLength.HasValue || request.ExamTypeStart.HasValue != request.ExamTypeLength.HasValue)
        {
            throw new ArgumentException("İsteğe bağlı optik alanların başlangıç ve uzunluk değerleri birlikte girilmelidir.");
        }

        if (request.BlankMarkChar == request.DoubleMarkChar) throw new ArgumentException("Boş işaret ve çift işaret karakterleri farklı olmalıdır.");
        var fields = new List<(int Start, int Length)>
        {
            (request.StudentNumberStart, request.StudentNumberLength),
            (request.BookletTypeStart, request.BookletTypeLength),
            (request.AnswersStart, request.AnswersLength)
        };
        if (request.StudentNameStart.HasValue) fields.Add((request.StudentNameStart.Value, request.StudentNameLength!.Value));
        if (request.ExamTypeStart.HasValue) fields.Add((request.ExamTypeStart.Value, request.ExamTypeLength!.Value));
        if (fields.Any(item => item.Start < 0 || item.Length <= 0)) throw new ArgumentException("Optik alan konumları geçersiz.");
        for (var first = 0; first < fields.Count; first++)
        {
            for (var second = first + 1; second < fields.Count; second++)
            {
                var overlaps = fields[first].Start < fields[second].Start + fields[second].Length
                    && fields[second].Start < fields[first].Start + fields[first].Length;
                if (overlaps) throw new ArgumentException("Optik alanlar çakışamaz.");
            }
        }
    }

    private static OpticalTemplateResponse ToResponse(OpticalTemplate template, IReadOnlyDictionary<Guid, string> facultyNames)
    {
        var current = template.Versions.OrderByDescending(item => item.VersionNo).First();
        var facultyName = template.FacultyId.HasValue && facultyNames.TryGetValue(template.FacultyId.Value, out var name) ? name : string.Empty;
        return new OpticalTemplateResponse(template.Id, template.Name, template.IsDefault, template.Versions.Count, ToVersionResponse(current, null), template.CreatedAt, template.FacultyId, facultyName);
    }

    private static OpticalTemplateVersionResponse ToVersionResponse(OpticalTemplateVersion item, IReadOnlyDictionary<Guid, string>? creatorNames)
    {
        return new OpticalTemplateVersionResponse(
            item.Id,
            item.VersionNo,
            item.StudentNumberStart,
            item.StudentNumberLength,
            item.StudentNameStart,
            item.StudentNameLength,
            item.BookletTypeStart,
            item.BookletTypeLength,
            item.ExamTypeStart,
            item.ExamTypeLength,
            item.AnswersStart,
            item.AnswersLength,
            item.BlankMarkChar,
            item.DoubleMarkChar,
            item.EncodingMode,
            item.CreatedAt,
            item.CreatedByUserId,
            item.CreatedByUserId.HasValue && creatorNames is not null && creatorNames.TryGetValue(item.CreatedByUserId.Value, out var creator) ? creator : string.Empty);
    }
}
