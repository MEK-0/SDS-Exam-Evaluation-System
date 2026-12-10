// Sınav tarihi ve sınav değerlendirmesi metnini okur ve denetim kaydıyla kaydeder.
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class ExamReportInfoService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog auditLog) : IExamReportInfoService
{
    public async Task<ExamReportInfoResponse?> GetAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        await ReportVisibility.EnsureVisibleAsync(dbContext, accessPolicy, exam.CourseId, cancellationToken);
        return ToResponse(exam) with { IsLocked = !await IsTermOpenAsync(exam.CourseId, cancellationToken) };
    }

    public async Task<ExamReportInfoResponse?> SaveAsync(Guid examId, SaveExamReportInfoRequest request, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) return null;
        await EnsureTermOpenAsync(exam.CourseId, cancellationToken);
        var note = NormalizeNote(request.EvaluationNote);
        if (exam.ExamDate == request.ExamDate && exam.EvaluationNote == note) return ToResponse(exam);
        var previous = Describe(exam);
        exam.ExamDate = request.ExamDate;
        exam.EvaluationNote = note;
        await auditLog.WriteAsync(AuditActions.ExamReportInfoSaved, "Exam", exam.Id, previous, Describe(exam), null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResponse(exam);
    }

    private async Task EnsureTermOpenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await IsTermOpenAsync(courseId, cancellationToken)) throw new InvalidOperationException("Kapalı ya da arşivlenmiş dönemdeki sınavın tarihi ve değerlendirme metni değiştirilemez.");
    }

    private async Task<bool> IsTermOpenAsync(Guid courseId, CancellationToken cancellationToken)
    {
        var status = await dbContext.Courses.AsNoTracking()
            .Where(item => item.Id == courseId)
            .Select(item => item.Term.Status)
            .SingleAsync(cancellationToken);
        return status == TermStatus.Open;
    }

    private static string? NormalizeNote(string? value)
    {
        var note = value is null ? string.Empty : ReportCells.Clean(value).Trim();
        if (note.Length > SaveExamReportInfoRequest.MaximumNoteLength) throw new ArgumentException("Sınavın değerlendirmesi en fazla 2000 karakter olabilir.");
        return note.Length == 0 ? null : note;
    }

    private static string Describe(Exam exam)
    {
        var date = exam.ExamDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-";
        return $"SınavTarihi={date};Değerlendirme={exam.EvaluationNote ?? "-"}";
    }

    private static ExamReportInfoResponse ToResponse(Exam exam)
    {
        return new ExamReportInfoResponse(exam.Id, exam.ExamDate, exam.EvaluationNote);
    }
}
