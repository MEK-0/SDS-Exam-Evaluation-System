// Kapalı ve arşiv dönemde sınav, not ve öğrenme çıktısı yazma işlemlerini reddeder.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class TermWriteGuard
{
    private const string ArchivedMessage = "Arşivlenmiş dönemde sınav ve not bilgileri değiştirilemez.";
    private const string ClosedMessage = "Kapalı dönemde bu işlem yapılamaz; yalnız tamamlanmış sınavda gerekçeli not düzeltmesi ve geri alma yapılabilir.";

    public const string OutcomesLockedMessage = "Kapalı ya da arşivlenmiş dönemde dersin öğrenme çıktıları değiştirilemez.";

    public static async Task EnsureOutcomesEditableAsync(SdsDbContext dbContext, Guid courseId, CancellationToken cancellationToken)
    {
        if (!await IsOpenAsync(dbContext, courseId, cancellationToken)) throw new InvalidOperationException(OutcomesLockedMessage);
    }

    public static async Task<bool> IsOpenAsync(SdsDbContext dbContext, Guid courseId, CancellationToken cancellationToken)
    {
        return await GetStatusAsync(dbContext, courseId, cancellationToken) == TermStatus.Open;
    }

    public static async Task EnsureOpenAsync(SdsDbContext dbContext, Guid courseId, CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(dbContext, courseId, cancellationToken);
        if (status == TermStatus.Archived) throw new InvalidOperationException(ArchivedMessage);
        if (status == TermStatus.Closed) throw new InvalidOperationException(ClosedMessage);
    }

    public static async Task EnsureCorrectableAsync(SdsDbContext dbContext, Exam exam, CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(dbContext, exam.CourseId, cancellationToken);
        if (status == TermStatus.Archived) throw new InvalidOperationException(ArchivedMessage);
        if (status == TermStatus.Closed && exam.Status != ExamStatus.Completed) throw new InvalidOperationException(ClosedMessage);
    }

    private static Task<TermStatus> GetStatusAsync(SdsDbContext dbContext, Guid courseId, CancellationToken cancellationToken)
    {
        return dbContext.Courses.AsNoTracking().Where(item => item.Id == courseId).Select(item => item.Term.Status).SingleAsync(cancellationToken);
    }
}
