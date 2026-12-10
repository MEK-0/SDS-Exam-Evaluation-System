// Denetim kayıtlarını yönetim kapsamına göre salt okunur listeler ve üç işlem türünü yeni ters kayıtla geri alır.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Audit;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Reports;

namespace SDS.Infrastructure.Services;

public sealed class AuditQueryService(SdsDbContext dbContext, ICurrentUser currentUser, IAccessPolicy accessPolicy, IGradeService gradeService, IAuditLog auditLog, IGradingPolicyReader? policyReader = null) : IAuditQueryService
{
    private readonly IGradingPolicyReader policies = policyReader ?? new GradingPolicyReader(dbContext);

    private const string ReplacedMarker = "Replaced";
    private const string ChangedMatchMessage = "Eşleştirme kararı sonradan değiştirildiği için geri alınamaz.";

    public async Task<AuditEntryPageResponse> GetAsync(AuditEntryQuery query, CancellationToken cancellationToken)
    {
        var (entries, scope) = await FilterAsync(query, cancellationToken);
        var canManage = scope.DeanFacultyIds.Count > 0 || scope.HeadDepartmentIds.Count > 0;
        var total = await entries.CountAsync(cancellationToken);
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var rows = await entries
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new
            {
                Entry = item,
                ActorName = item.ActorUser == null ? null : item.ActorUser.DisplayName
            })
            .ToListAsync(cancellationToken);
        var ids = rows.Select(item => item.Entry.Id).ToList();
        var reversals = await dbContext.AuditEntries.AsNoTracking()
            .Where(item => item.ReversesEntryId != null && ids.Contains(item.ReversesEntryId.Value))
            .Select(item => new { item.Id, Reverses = item.ReversesEntryId!.Value })
            .ToDictionaryAsync(item => item.Reverses, item => item.Id, cancellationToken);
        var courses = await LoadCoursesAsync(rows.Select(item => item.Entry.CourseId), cancellationToken);
        var items = rows.Select(row =>
        {
            var entry = row.Entry;
            var course = entry.CourseId.HasValue && courses.TryGetValue(entry.CourseId.Value, out var found) ? found : null;
            var reversedBy = reversals.TryGetValue(entry.Id, out var reversalId) ? reversalId : (Guid?)null;
            var canUndo = canManage && reversedBy is null && IsUndoable(entry);
            return new AuditEntryResponse(entry.Id, entry.CreatedAt, entry.ActorUserId, row.ActorName, entry.Action, entry.TargetType, entry.TargetId, entry.CourseId, course?.Code, course?.Name, entry.OldValue, entry.NewValue, entry.Reason, entry.ReversesEntryId, reversedBy, canUndo);
        }).ToList();
        return new AuditEntryPageResponse(items, page, pageSize, total);
    }

    public async Task<ReportFile> ExportAsync(AuditEntryQuery query, ReportFormat format, CancellationToken cancellationToken)
    {
        if (format != ReportFormat.Pdf) throw new ArgumentException("İşlem kayıtları yalnızca PDF olarak dışa aktarılabilir.");
        var (entries, scope) = await FilterAsync(query, cancellationToken);
        var total = await entries.CountAsync(cancellationToken);
        var rows = await entries
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Take(AuditExportLimits.MaxRows)
            .Select(item => new
            {
                item.CreatedAt,
                ActorName = item.ActorUser == null ? null : item.ActorUser.DisplayName,
                item.Action,
                item.TargetType,
                item.CourseId,
                item.OldValue,
                item.NewValue,
                item.Reason
            })
            .ToListAsync(cancellationToken);
        var courses = await LoadCoursesAsync(rows.Select(item => item.CourseId), cancellationToken);
        var exportRows = rows.Select(row =>
        {
            var course = row.CourseId.HasValue && courses.TryGetValue(row.CourseId.Value, out var found) ? found : null;
            return new AuditExportRow(row.CreatedAt, row.ActorName, row.Action, row.TargetType, course?.Code, course?.Name, row.OldValue, row.NewValue, row.Reason);
        }).ToList();
        var actorId = currentUser.Get().Id;
        var generatedBy = actorId.HasValue
            ? await dbContext.Users.AsNoTracking().Where(item => item.Id == actorId.Value).Select(item => item.DisplayName).SingleOrDefaultAsync(cancellationToken)
            : null;
        var summary = await DescribeFiltersAsync(query, cancellationToken);
        var generatedAt = DateTime.UtcNow;
        var input = new AuditExportInput(exportRows, total, summary, generatedBy ?? "—", generatedAt);
        var content = ReportRenderer.Render(AuditExportDocumentBuilder.Build(input), format);
        var facultyId = await ResolveExportFacultyAsync(scope, cancellationToken);
        await auditLog.WriteAsync(AuditActions.AuditLogExported, AuditTargetTypes.AuditLog, null, null, $"{summary}; Kayıt={exportRows.Count}/{total}", null, cancellationToken, new AuditContext(FacultyId: facultyId));
        await dbContext.SaveChangesAsync(cancellationToken);
        var localDate = AuditExportDocumentBuilder.FormatDateTime(generatedAt)[..10].Split('.');
        return new ReportFile(content, ReportFormats.ContentType(format), $"islem-kayitlari-{localDate[2]}{localDate[1]}{localDate[0]}.pdf");
    }

    private async Task<(IQueryable<AuditEntry> Entries, ManagementScope Scope)> FilterAsync(AuditEntryQuery query, CancellationToken cancellationToken)
    {
        var user = currentUser.Get();
        if (user.Id is null) throw new UnauthorizedAccessException("Denetim kaydını görüntüleme yetkiniz yok.");
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        var entries = user.IsSystemAdmin
            ? SystemAdminEntries()
            : await ScopedEntriesAsync(user.Id.Value, scope, cancellationToken);
        if (query.From.HasValue) entries = entries.Where(item => item.CreatedAt >= query.From.Value);
        if (query.To.HasValue) entries = entries.Where(item => item.CreatedAt <= query.To.Value);
        if (!string.IsNullOrWhiteSpace(query.Action)) entries = entries.Where(item => item.Action == query.Action);
        if (query.ActorUserId.HasValue) entries = entries.Where(item => item.ActorUserId == query.ActorUserId);
        if (!string.IsNullOrWhiteSpace(query.TargetType)) entries = entries.Where(item => item.TargetType == query.TargetType);
        if (query.CourseId.HasValue) entries = entries.Where(item => item.CourseId == query.CourseId);
        return (entries, scope);
    }

    private IQueryable<AuditEntry> SystemAdminEntries()
    {
        var actions = AuditActions.SystemAdminVisible.ToList();
        return dbContext.AuditEntries.AsNoTracking().Where(item => actions.Contains(item.Action));
    }

    private async Task<IQueryable<AuditEntry>> ScopedEntriesAsync(Guid userId, ManagementScope scope, CancellationToken cancellationToken)
    {
        var faculties = scope.DeanFacultyIds.ToList();
        var departments = scope.HeadDepartmentIds.ToList();
        var responsibleCourseIds = await dbContext.CourseStaff.AsNoTracking()
            .Where(item => item.UserId == userId && item.Kind == CourseStaffKind.Responsible)
            .Select(item => item.CourseId)
            .ToListAsync(cancellationToken);
        return dbContext.AuditEntries.AsNoTracking().Where(item =>
            item.ActorUserId == userId
            || item.FacultyId != null && faculties.Contains(item.FacultyId.Value)
            || item.CourseId != null && dbContext.Courses.Any(course => course.Id == item.CourseId && departments.Contains(course.DepartmentId))
            || item.CourseId != null && responsibleCourseIds.Contains(item.CourseId.Value)
                && dbContext.CourseStaff.Any(staff => staff.CourseId == item.CourseId && staff.Kind == CourseStaffKind.Assistant && staff.UserId == item.ActorUserId));
    }

    private async Task<Dictionary<Guid, CourseLabel>> LoadCoursesAsync(IEnumerable<Guid?> courseIds, CancellationToken cancellationToken)
    {
        var ids = courseIds.Where(item => item.HasValue).Select(item => item!.Value).Distinct().ToList();
        return await dbContext.Courses.AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new CourseLabel(item.Id, item.Code, item.Name))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
    }

    private async Task<string> DescribeFiltersAsync(AuditEntryQuery query, CancellationToken cancellationToken)
    {
        var parts = new List<string>();
        if (query.From.HasValue || query.To.HasValue)
        {
            var from = query.From.HasValue ? AuditExportDocumentBuilder.FormatDateTime(query.From.Value.ToUniversalTime())[..10] : "…";
            var to = query.To.HasValue ? AuditExportDocumentBuilder.FormatDateTime(query.To.Value.ToUniversalTime())[..10] : "…";
            parts.Add($"Tarih: {from} – {to}");
        }
        if (query.ActorUserId.HasValue)
        {
            var name = await dbContext.Users.AsNoTracking().Where(item => item.Id == query.ActorUserId.Value).Select(item => item.DisplayName).SingleOrDefaultAsync(cancellationToken);
            parts.Add($"Kullanıcı: {name ?? query.ActorUserId.Value.ToString()}");
        }
        if (!string.IsNullOrWhiteSpace(query.Action)) parts.Add($"İşlem: {AuditLabels.Action(query.Action)}");
        if (!string.IsNullOrWhiteSpace(query.TargetType)) parts.Add($"Kayıt türü: {AuditLabels.TargetType(query.TargetType)}");
        if (query.CourseId.HasValue)
        {
            var courses = await LoadCoursesAsync([query.CourseId], cancellationToken);
            parts.Add($"Ders: {(courses.TryGetValue(query.CourseId.Value, out var course) ? course.Code : query.CourseId.Value.ToString())}");
        }
        return parts.Count == 0 ? "Filtre uygulanmadı" : string.Join("; ", parts);
    }

    private async Task<Guid?> ResolveExportFacultyAsync(ManagementScope scope, CancellationToken cancellationToken)
    {
        if (scope.DeanFacultyIds.Count > 0) return scope.DeanFacultyIds.First();
        if (scope.HeadDepartmentIds.Count == 0) return null;
        var departmentId = scope.HeadDepartmentIds.First();
        return await dbContext.Departments.AsNoTracking().Where(item => item.Id == departmentId).Select(item => (Guid?)item.FacultyId).SingleOrDefaultAsync(cancellationToken);
    }

    private sealed record CourseLabel(Guid Id, string Code, string Name);

    public async Task<AuditEntryResponse?> UndoAsync(Guid entryId, UndoAuditEntryRequest request, CancellationToken cancellationToken)
    {
        var entry = await dbContext.AuditEntries.AsNoTracking().SingleOrDefaultAsync(item => item.Id == entryId, cancellationToken);
        if (entry?.CourseId is null) return null;
        var scope = await accessPolicy.GetManagementScopeAsync(cancellationToken);
        if (scope.DeanFacultyIds.Count == 0 && scope.HeadDepartmentIds.Count == 0) throw new UnauthorizedAccessException("Denetim kaydını geri alma yetkiniz yok.");
        if (!await accessPolicy.CanReadCourseAsync(entry.CourseId.Value, cancellationToken)) return null;
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new ArgumentException("Geri alma için gerekçe girilmelidir.");
        var reason = request.Reason.Trim();
        if (reason.Length > 1000) throw new ArgumentException("Gerekçe en fazla 1000 karakter olabilir.");
        if (!AuditActions.Undoable.Contains(entry.Action)) throw new InvalidOperationException("Bu işlem türü geri alınamaz.");
        if (await dbContext.AuditEntries.AnyAsync(item => item.ReversesEntryId == entryId, cancellationToken)) throw new InvalidOperationException("Bu işlem daha önce geri alınmış.");
        var actorId = currentUser.Get().Id ?? throw new InvalidOperationException("Oturum kullanıcısı bulunamadı.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var undoAction = entry.Action switch
        {
            AuditActions.GradeAdjusted => await UndoGradeAdjustmentAsync(entry, reason, actorId, cancellationToken),
            AuditActions.BonusApplied => await UndoBonusAsync(entry, reason, actorId, cancellationToken),
            AuditActions.MatchCreated or AuditActions.MatchAbsent or AuditActions.MatchOpticalIgnored => await UndoMatchDecisionAsync(entry, actorId, cancellationToken),
            _ => await UndoCancellationDecisionAsync(entry, cancellationToken)
        };
        var courseId = entry.CourseId.Value;
        await auditLog.WriteAsync(undoAction.Action, undoAction.TargetType, undoAction.TargetId, undoAction.OldValue, undoAction.NewValue, reason, cancellationToken, new AuditContext(CourseId: courseId, ReversesEntryId: entry.Id));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException?.Message.Contains("ReversesEntryId") == true)
        {
            throw new InvalidOperationException("Bu işlem daha önce geri alınmış.", exception);
        }
        await new TermResultFreezer(dbContext, policies).RefreshCourseAsync(courseId, auditLog, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var created = await dbContext.AuditEntries.AsNoTracking().SingleAsync(item => item.ReversesEntryId == entryId, cancellationToken);
        var course = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => new { item.Code, item.Name }).SingleOrDefaultAsync(cancellationToken);
        var actorName = await dbContext.Users.AsNoTracking().Where(item => item.Id == actorId).Select(item => item.DisplayName).SingleOrDefaultAsync(cancellationToken);
        return new AuditEntryResponse(created.Id, created.CreatedAt, created.ActorUserId, actorName, created.Action, created.TargetType, created.TargetId, created.CourseId, course?.Code, course?.Name, created.OldValue, created.NewValue, created.Reason, created.ReversesEntryId, null, false);
    }

    private static bool IsUndoable(AuditEntry entry)
    {
        if (entry.CourseId is null || !AuditActions.Undoable.Contains(entry.Action)) return false;
        if (entry.Action == AuditActions.BonusApplied) return entry.TargetType == AuditTargetTypes.GradeBonus;
        var isMatchDecision = entry.Action is AuditActions.MatchCreated or AuditActions.MatchAbsent or AuditActions.MatchOpticalIgnored;
        return !(isMatchDecision && entry.OldValue == ReplacedMarker);
    }

    private async Task<UndoWrite> UndoGradeAdjustmentAsync(AuditEntry entry, string reason, Guid actorId, CancellationToken cancellationToken)
    {
        var adjustment = await dbContext.GradeAdjustments.Include(item => item.ExamResult).SingleOrDefaultAsync(item => item.Id == entry.TargetId, cancellationToken)
            ?? throw new InvalidOperationException("Geri alınacak not düzeltmesi artık bulunamıyor.");
        var exam = await dbContext.Exams.AsNoTracking().SingleAsync(item => item.Id == adjustment.ExamResult.ExamId, cancellationToken);
        if (exam.CourseId != entry.CourseId) throw new InvalidOperationException("Düzeltme kaydı bu dersle eşleşmiyor.");
        await TermWriteGuard.EnsureCorrectableAsync(dbContext, exam, cancellationToken);
        var hasLaterAdjustment = await dbContext.GradeAdjustments.AnyAsync(item => item.ExamResultId == adjustment.ExamResultId && item.Id != adjustment.Id && item.CreatedAt >= adjustment.CreatedAt, cancellationToken);
        if (hasLaterAdjustment) throw new InvalidOperationException("Bu düzeltmeden sonra aynı not için yeni bir düzeltme yapıldığı için geri alınamaz.");
        var result = adjustment.ExamResult;
        if (result.Status == GradeStatus.Absent) throw new InvalidOperationException("Sınava girmeyen öğrencinin notu geri alınamaz.");
        var current = result.AdjustedScore ?? result.RawScore ?? 0;
        result.AdjustedScore = adjustment.PreviousScore;
        result.UpdatedAt = DateTime.UtcNow;
        await ResultFinalizer.SyncAsync(result, policies, cancellationToken);
        var inverse = new GradeAdjustment
        {
            Id = Guid.NewGuid(),
            ExamResultId = result.Id,
            UserId = actorId,
            Type = GradeAdjustmentType.ManualOverride,
            Amount = adjustment.PreviousScore - current,
            PreviousScore = current,
            NewScore = adjustment.PreviousScore,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        };
        dbContext.GradeAdjustments.Add(inverse);
        return new UndoWrite(AuditActions.UndoGradeAdjustment, "GradeAdjustment", inverse.Id, Format(current), Format(inverse.NewScore));
    }

    private async Task<UndoWrite> UndoBonusAsync(AuditEntry entry, string reason, Guid actorId, CancellationToken cancellationToken)
    {
        if (entry.TargetType != AuditTargetTypes.GradeBonus) throw new InvalidOperationException("Bu bonus kaydı hangi notları kapsadığını göstermediği için geri alınamaz.");
        var members = await LoadBonusMembersAsync(entry, cancellationToken);
        var memberIds = members.Select(item => item.Id).ToHashSet();
        var resultIds = members.Select(item => item.ExamResultId).ToList();
        var results = await dbContext.ExamResults
            .Include(item => item.Exam)
            .Include(item => item.Adjustments)
            .Where(item => resultIds.Contains(item.Id))
            .ToListAsync(cancellationToken);
        if (results.Any(item => item.Exam.CourseId != entry.CourseId)) throw new InvalidOperationException("Bonus kaydı bu dersle eşleşmiyor.");
        foreach (var exam in results.Select(item => item.Exam).DistinctBy(item => item.Id)) await TermWriteGuard.EnsureCorrectableAsync(dbContext, exam, cancellationToken);
        var neutralizedIds = await ManualOverrideState.GetNeutralizedIdsAsync(dbContext, results, cancellationToken);
        var planned = new List<(ExamResult Result, GradeAdjustment Member, decimal Restored)>();
        foreach (var result in results)
        {
            var member = members.Single(item => item.ExamResultId == result.Id);
            if (result.Adjustments.Any(item => !memberIds.Contains(item.Id) && item.CreatedAt >= member.CreatedAt)) throw new InvalidOperationException("Bu bonustan sonra aynı notlardan biri için yeni bir düzeltme yapıldığı için geri alınamaz.");
            if (result.Status != GradeStatus.Graded) throw new InvalidOperationException("Sınava girmeyen öğrenci bulunduğu için bonus geri alınamaz.");
            planned.Add((result, member, await ResolveScoreWithoutBonusAsync(entry, result, member, memberIds, neutralizedIds, cancellationToken)));
        }

        foreach (var (result, member, restored) in planned)
        {
            var current = result.AdjustedScore ?? result.RawScore ?? 0;
            result.AdjustedScore = restored;
            result.UpdatedAt = DateTime.UtcNow;
            await ResultFinalizer.SyncAsync(result, policies, cancellationToken);
            dbContext.GradeAdjustments.Add(new GradeAdjustment
            {
                Id = Guid.NewGuid(),
                ExamResultId = result.Id,
                UserId = actorId,
                Type = GradeAdjustmentType.Bonus,
                Amount = -member.Amount,
                PreviousScore = current,
                NewScore = restored,
                Reason = reason,
                CreatedAt = DateTime.UtcNow
            });
        }
        return new UndoWrite(AuditActions.UndoGradeBonus, AuditTargetTypes.GradeBonus, entry.TargetId, entry.NewValue, null);
    }

    private async Task<List<GradeAdjustment>> LoadBonusMembersAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        var representative = await dbContext.GradeAdjustments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == entry.TargetId && item.Type == GradeAdjustmentType.Bonus, cancellationToken);
        if (representative?.IdempotencyKey is null) throw new InvalidOperationException("Geri alınacak bonus kaydı artık bulunamıyor.");
        var prefix = representative.IdempotencyKey[..^representative.ExamResultId.ToString().Length];
        var candidates = await dbContext.GradeAdjustments
            .Where(item => item.Type == GradeAdjustmentType.Bonus && item.IdempotencyKey != null && item.IdempotencyKey.StartsWith(prefix))
            .ToListAsync(cancellationToken);
        return candidates.Where(item => item.IdempotencyKey == prefix + item.ExamResultId).ToList();
    }

    private async Task<decimal> ResolveScoreWithoutBonusAsync(
        AuditEntry entry,
        ExamResult result,
        GradeAdjustment member,
        IReadOnlySet<Guid> memberIds,
        IReadOnlySet<Guid> neutralizedIds,
        CancellationToken cancellationToken)
    {
        var isRecalculable = result.Exam.EvaluationType != EvaluationType.OpenEnded
            && result.ScaledScore.HasValue
            && !ManualOverrideState.HasActiveOverride(result, neutralizedIds);
        if (isRecalculable)
        {
            var otherBonus = result.Adjustments.Where(item => item.Type == GradeAdjustmentType.Bonus && !memberIds.Contains(item.Id)).Sum(item => item.Amount);
            return decimal.Round(Math.Clamp(result.ScaledScore!.Value + otherBonus, 0, 100), 2, MidpointRounding.AwayFromZero);
        }

        var wasRegraded = result.AdjustedScore != member.NewScore || await dbContext.AuditEntries.AnyAsync(
            item => item.CreatedAt >= entry.CreatedAt
                && (item.Action == AuditActions.OpenEndedGradeSaved && item.TargetId == result.Id
                    || item.Action == AuditActions.OpenEndedGradesImported && item.TargetId == result.ExamId),
            cancellationToken);
        if (wasRegraded) throw new InvalidOperationException("Notlardan biri bonustan sonra değiştiği için bonus geri alınamaz.");
        return member.PreviousScore;
    }

    private async Task<UndoWrite> UndoMatchDecisionAsync(AuditEntry entry, Guid actorId, CancellationToken cancellationToken)
    {
        if (entry.OldValue == ReplacedMarker) throw new InvalidOperationException("Bu karar mevcut bir eşleştirmenin yerine geçtiği için geri alınamaz; eşleştirmeyi elle düzeltin.");
        var match = await dbContext.StudentMatches.Include(item => item.Exam).SingleOrDefaultAsync(item => item.Id == entry.TargetId && item.MatchType == StudentMatchType.Manual, cancellationToken)
            ?? throw new InvalidOperationException(ChangedMatchMessage);
        if (match.Exam.CourseId != entry.CourseId) throw new InvalidOperationException("Eşleştirme kaydı bu dersle eşleşmiyor.");
        await TermWriteGuard.EnsureOpenAsync(dbContext, match.Exam.CourseId, cancellationToken);
        if (match.Exam.Status == ExamStatus.Completed) throw new InvalidOperationException("Tamamlanmış sınavda eşleştirme kararı geri alınamaz.");
        var hasLaterDecision = await dbContext.AuditEntries.AnyAsync(item => item.TargetType == "StudentMatch" && item.TargetId == match.Id && item.Id != entry.Id && item.CreatedAt >= entry.CreatedAt, cancellationToken);
        if (hasLaterDecision || !IsUnchangedSince(entry, match)) throw new InvalidOperationException(ChangedMatchMessage);
        dbContext.StudentMatchAudits.Add(new StudentMatchAudit
        {
            Id = Guid.NewGuid(),
            ExamId = match.ExamId,
            PreviousImportedStudentId = match.ImportedStudentId,
            PreviousOpticalExamRecordId = match.OpticalExamRecordId,
            UserId = actorId,
            OccurredAt = DateTime.UtcNow,
            Action = "UndoDecision"
        });
        dbContext.StudentMatches.Remove(match);
        match.Exam.MatchingConfirmed = false;
        match.Exam.MatchingUpdatedAt = DateTime.UtcNow;
        return new UndoWrite(AuditActions.UndoMatchDecision, "StudentMatch", match.Id, entry.NewValue, null);
    }

    private static bool IsUnchangedSince(AuditEntry entry, StudentMatch match)
    {
        var expectedStatus = entry.Action == AuditActions.MatchCreated ? StudentMatchStatus.Matched : StudentMatchStatus.Absent;
        var parts = new List<string>();
        if (match.ImportedStudentId.HasValue) parts.Add($"StudentId={match.ImportedStudentId}");
        if (match.OpticalExamRecordId.HasValue) parts.Add($"OpticalRecordId={match.OpticalExamRecordId}");
        return match.Status == expectedStatus && entry.NewValue == string.Join(';', parts);
    }

    private async Task<UndoWrite> UndoCancellationDecisionAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        var suggestion = await dbContext.QuestionCancellationSuggestions.Include(item => item.Exam).SingleOrDefaultAsync(item => item.Id == entry.TargetId, cancellationToken)
            ?? throw new InvalidOperationException("Geri alınacak iptal önerisi artık bulunamıyor.");
        if (suggestion.Exam.CourseId != entry.CourseId) throw new InvalidOperationException("İptal önerisi bu dersle eşleşmiyor.");
        var expected = entry.Action == AuditActions.CancellationApproved ? CancellationSuggestionStatus.Approved : CancellationSuggestionStatus.Rejected;
        if (suggestion.Status != expected) throw new InvalidOperationException("İptal önerisinin durumu değiştiği için karar geri alınamaz.");
        await TermWriteGuard.EnsureOpenAsync(dbContext, suggestion.Exam.CourseId, cancellationToken);
        if (suggestion.Exam.Status == ExamStatus.Completed) throw new InvalidOperationException("Tamamlanmış sınavda iptal kararı geri alınamaz.");
        if (expected == CancellationSuggestionStatus.Approved) await RestoreCancelledQuestionAsync(entry, suggestion, cancellationToken);
        suggestion.Status = CancellationSuggestionStatus.Pending;
        suggestion.DecidedAt = null;
        suggestion.DecidedByUserId = null;
        return new UndoWrite(AuditActions.UndoCancellationDecision, "CancellationSuggestion", suggestion.Id, expected.ToString(), CancellationSuggestionStatus.Pending.ToString());
    }

    private async Task RestoreCancelledQuestionAsync(AuditEntry entry, QuestionCancellationSuggestion suggestion, CancellationToken cancellationToken)
    {
        var target = await dbContext.BookletQuestions
            .SingleOrDefaultAsync(item => item.ExamBooklet.ExamAnswerKey.ExamId == suggestion.ExamId && item.ExamBooklet.BookletCode == suggestion.TargetBookletCode && item.DisplayQuestionNumber == suggestion.TargetQuestionNumber, cancellationToken);
        if (target is null || target.Status != ExamQuestionStatus.Cancelled) throw new InvalidOperationException("Soru artık iptal durumunda olmadığı için karar geri alınamaz.");
        var previous = (entry.OldValue ?? string.Empty).Split('|');
        if (previous.Length != 2 || !Enum.TryParse<ExamQuestionStatus>(previous[0], out var status) || !Enum.TryParse<QuestionCancellationPolicy>(previous[1], out var policy)) throw new InvalidOperationException("Önceki soru durumu okunamadığı için karar geri alınamaz.");
        target.Status = status;
        target.CancellationPolicy = policy;
        await dbContext.SaveChangesAsync(cancellationToken);
        if (!await dbContext.ExamResults.AnyAsync(item => item.ExamId == suggestion.ExamId, cancellationToken)) return;
        var recalculated = await gradeService.CalculateAsync(suggestion.ExamId, cancellationToken);
        if (recalculated is null) throw new InvalidOperationException("Notlar hesaplanmış olduğundan geri alma sonrası yeniden hesaplama için ders personeli yetkisi gerekir.");
    }

    private static string Format(decimal value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record UndoWrite(string Action, string TargetType, Guid? TargetId, string? OldValue, string? NewValue);
}
