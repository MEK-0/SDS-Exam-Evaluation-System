// Tamamlanmış karma sınavda yanlışlıkla devamsız işaretlenen öğrencinin optik kaydını bulup puanını geri getirir.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

public sealed partial class OpenEndedService
{
    private async Task<Dictionary<Guid, OpticalExamRecord>> FindRestorableRecordsAsync(Guid examId, IReadOnlyCollection<ImportedStudent> students, CancellationToken cancellationToken)
    {
        var records = await dbContext.OpticalExamRecords.AsNoTracking()
            .Where(item => item.ExamImport.ExamId == examId && item.IsValid && !item.IsAnswerKey)
            .ToListAsync(cancellationToken);
        var usedIds = (await dbContext.StudentMatches.AsNoTracking()
            .Where(item => item.ExamId == examId && item.ImportedStudentId != null && item.OpticalExamRecordId != null)
            .Select(item => item.OpticalExamRecordId!.Value)
            .ToListAsync(cancellationToken)).ToHashSet();
        var byNumber = records.ToLookup(item => StudentMatchingService.Normalize(item.StudentNumber), StringComparer.Ordinal);
        var restorable = new Dictionary<Guid, OpticalExamRecord>();
        foreach (var student in students)
        {
            var candidates = byNumber[StudentMatchingService.Normalize(student.StudentNumber)].ToList();
            if (candidates.Count == 1 && !usedIds.Contains(candidates[0].Id)) restorable[student.Id] = candidates[0];
        }
        return restorable;
    }

    private async Task<decimal?> RestoreOpticalScoreAsync(Exam exam, Guid studentId, CancellationToken cancellationToken)
    {
        var student = await dbContext.ImportedStudents.AsNoTracking().SingleAsync(item => item.Id == studentId, cancellationToken);
        var records = await FindRestorableRecordsAsync(exam.Id, [student], cancellationToken);
        if (!records.TryGetValue(studentId, out var record)) return null;
        var booklets = await dbContext.ExamBooklets.AsNoTracking()
            .Include(item => item.Questions)
            .ThenInclude(item => item.ExamQuestion)
            .Where(item => item.ExamAnswerKey.ExamId == exam.Id)
            .ToListAsync(cancellationToken);
        var booklet = booklets.SingleOrDefault(item => item.BookletCode.Equals(record.BookletType.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{student.StudentNumber} öğrencisinin kitapçığı için cevap anahtarı bulunamadı.");
        var template = await dbContext.OpticalTemplateVersions.AsNoTracking().SingleAsync(item => item.Id == exam.OpticalTemplateVersionId, cancellationToken);
        await LinkOpticalRecordAsync(exam, studentId, record.Id, cancellationToken);
        return GradeService.CalculateScore(record.Answers, booklet, template);
    }

    private async Task LinkOpticalRecordAsync(Exam exam, Guid studentId, Guid recordId, CancellationToken cancellationToken)
    {
        var matches = await dbContext.StudentMatches
            .Where(item => item.ExamId == exam.Id && (item.ImportedStudentId == studentId || item.OpticalExamRecordId == recordId))
            .ToListAsync(cancellationToken);
        var userId = currentUser.Get().Id ?? throw new InvalidOperationException("Oturum kullanıcısı bulunamadı.");
        var match = matches.SingleOrDefault(item => item.ImportedStudentId == studentId);
        dbContext.StudentMatches.RemoveRange(matches.Where(item => item.ImportedStudentId != studentId));
        if (match is null)
        {
            match = new StudentMatch { Id = Guid.NewGuid(), ExamId = exam.Id, ImportedStudentId = studentId };
            dbContext.StudentMatches.Add(match);
        }
        match.OpticalExamRecordId = recordId;
        match.MatchType = StudentMatchType.Manual;
        match.Status = StudentMatchStatus.Matched;
        match.IsAbsent = false;
        match.MatchedAt = DateTime.UtcNow;
        match.MatchedByUserId = userId;
        dbContext.StudentMatchAudits.Add(new StudentMatchAudit { Id = Guid.NewGuid(), ExamId = exam.Id, StudentMatchId = match.Id, NewImportedStudentId = studentId, NewOpticalExamRecordId = recordId, UserId = userId, OccurredAt = DateTime.UtcNow, Action = "RestoreOptical" });
        await auditLog.WriteAsync(AuditActions.MatchCreated, "StudentMatch", match.Id, "Replaced", $"StudentId={studentId};OpticalRecordId={recordId}", "Devamsız öğrenci notlandırılırken optik kaydı geri bağlandı.", cancellationToken, new AuditContext(CourseId: exam.CourseId));
    }
}
