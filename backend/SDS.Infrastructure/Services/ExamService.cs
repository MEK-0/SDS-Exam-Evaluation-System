// Sınav taslağı oluşturma, listeleme ve silme işlemlerini yürütür.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Exams;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class ExamService(SdsDbContext dbContext, IAccessPolicy accessPolicy, IAuditLog? auditLog = null) : IExamService
{
    public async Task<IReadOnlyCollection<ExamResponse>?> GetCourseExamsAsync(Guid courseId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanReadCourseAsync(courseId, cancellationToken)) return null;
        var exams = await dbContext.Exams
            .AsNoTracking()
            .Include(item => item.OpticalTemplateVersion)
            .ThenInclude(item => item.OpticalTemplate)
            .Where(item => item.CourseId == courseId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        return exams.Select(InfrastructureServiceSupport.ToResponse).ToList();
    }

    public async Task<ExamResponse?> GetExamAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams
            .AsNoTracking()
            .Include(item => item.OpticalTemplateVersion)
            .ThenInclude(item => item.OpticalTemplate)
            .SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanReadCourseAsync(exam.CourseId, cancellationToken)) return null;
        return InfrastructureServiceSupport.ToResponse(exam);
    }

    public async Task<ExamResponse?> CreateExamAsync(Guid courseId, CreateExamRequest request, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanEditCourseAsync(courseId, cancellationToken)) return null;
        await TermWriteGuard.EnsureOpenAsync(dbContext, courseId, cancellationToken);
        if (!Enum.IsDefined(request.ExamType) || !Enum.IsDefined(request.EvaluationType)) throw new ArgumentException("Geçersiz sınav veya değerlendirme türü.");
        var version = await ResolveTemplateVersionAsync(courseId, request.OpticalTemplateId, cancellationToken);
        var exam = new Exam
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            ExamType = request.ExamType,
            EvaluationType = request.EvaluationType,
            Status = ExamStatus.Draft,
            CreatedAt = DateTime.UtcNow,
            OpticalTemplateVersionId = version.Id
        };
        dbContext.Exams.Add(exam);
        await dbContext.SaveChangesAsync(cancellationToken);
        return InfrastructureServiceSupport.ToResponse(exam, version);
    }

    public async Task<bool> DeleteExamAsync(Guid examId, CancellationToken cancellationToken)
    {
        var exam = await dbContext.Exams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == examId, cancellationToken);
        if (exam is null || !await accessPolicy.CanEditCourseAsync(exam.CourseId, cancellationToken)) return false;
        await TermWriteGuard.EnsureOpenAsync(dbContext, exam.CourseId, cancellationToken);
        InfrastructureServiceSupport.EnsureNotCompleted(exam, "Tamamlanmış sınav silinemez; not değişikliği için gerekçeli düzeltme kullanın.");
        var audit = auditLog ?? throw new InvalidOperationException("Denetim kaydı servisi bulunamadı.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.BookletMappingSuggestions
            .Where(item => item.ExamId == examId)
            .ExecuteDeleteAsync(cancellationToken);
        await dbContext.BookletQuestionMappings
            .Where(item => item.ExamId == examId)
            .ExecuteDeleteAsync(cancellationToken);
        await dbContext.BookletQuestions
            .Where(item => item.ExamBooklet.ExamAnswerKey.ExamId == examId)
            .ExecuteDeleteAsync(cancellationToken);
        var summary = $"{exam.ExamType}/{exam.EvaluationType}/{exam.ExamDate?.ToString("yyyy-MM-dd") ?? "-"}";
        await audit.WriteAsync(AuditActions.ExamDeleted, "Exam", examId, summary, null, null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Exams
            .Where(item => item.Id == examId)
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<OpticalTemplateVersion> ResolveTemplateVersionAsync(Guid courseId, Guid? templateId, CancellationToken cancellationToken)
    {
        var facultyId = await dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Department.FacultyId).SingleAsync(cancellationToken);
        var templates = dbContext.OpticalTemplates.AsNoTracking().Where(item => item.FacultyId == null || item.FacultyId == facultyId);
        var template = templateId.HasValue
            ? await templates.SingleOrDefaultAsync(item => item.Id == templateId.Value, cancellationToken)
            : await templates.Where(item => item.IsDefault).OrderBy(item => item.FacultyId == null).FirstOrDefaultAsync(cancellationToken);
        if (template is null)
        {
            throw templateId.HasValue
                ? new KeyNotFoundException("Seçilen optik şablon bulunamadı.")
                : new InvalidOperationException("Fakülteniz için varsayılan optik şablon tanımlı değil. Önce bir optik şablonu varsayılan yapın ya da şablon seçin.");
        }

        var version = await dbContext.OpticalTemplateVersions
            .AsNoTracking()
            .Include(item => item.OpticalTemplate)
            .Where(item => item.OpticalTemplateId == template.Id)
            .OrderByDescending(item => item.VersionNo)
            .FirstAsync(cancellationToken);
        return version;
    }
}
