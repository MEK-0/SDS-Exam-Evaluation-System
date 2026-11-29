// Denetim kaydını veritabanı bağlamına ekler; kayıt çağıranın SaveChanges çağrısıyla aynı işlemde yazılır.
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class AuditLog(SdsDbContext dbContext, ICurrentUser currentUser) : IAuditLog
{
    public Task WriteAsync(
        string action,
        string targetType,
        Guid? targetId,
        string? oldValue,
        string? newValue,
        string? reason,
        CancellationToken cancellationToken)
    {
        dbContext.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            ActorUserId = currentUser.Get().Id,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            OldValue = oldValue,
            NewValue = newValue,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
        return Task.CompletedTask;
    }
}
