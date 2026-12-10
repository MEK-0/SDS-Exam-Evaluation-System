// Üretilen yapay zekâ taslağının özetini kısa süre bellekte tutar; kayıtta metnin taslaktan değişip değişmediğini sunucunun belirlemesini sağlar.
using System.Collections.Concurrent;
using SDS.Application.ExamCommentary;

namespace SDS.Infrastructure.Services;

public sealed class CommentaryDraftStore : ICommentaryDraftStore
{
    private readonly ConcurrentDictionary<Guid, CommentaryDraftEntry> entries = new();

    public Guid Add(CommentaryDraftEntry entry)
    {
        Purge();
        var id = Guid.NewGuid();
        entries[id] = entry;
        return id;
    }

    public CommentaryDraftEntry? Find(Guid draftId, Guid scopeId, Guid userId)
    {
        if (!entries.TryGetValue(draftId, out var entry)) return null;
        if (entry.ExpiresAt <= DateTime.UtcNow) return null;
        return entry.ScopeId == scopeId && entry.UserId == userId ? entry : null;
    }

    private void Purge()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in entries.Where(item => item.Value.ExpiresAt <= now)) entries.TryRemove(pair.Key, out _);
    }
}
