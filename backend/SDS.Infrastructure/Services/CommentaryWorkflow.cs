// Sınav ve dönem değerlendirmesinin ortak parçalarını sağlar: metin normalleştirme, taslak özeti, kaynak belirleme, öneri serileştirme, oran denetimi ve kullanıcı adları.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDS.Application.ExamCommentary;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record StoredCommentary(CommentarySource Source, string Text, string? ModelName, string SuggestionsJson);

internal static class CommentaryWorkflow
{
    public const decimal RateTolerance = 1m;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
    }

    public static string Hash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static string WriteSuggestions(IReadOnlyList<CommentarySuggestion> suggestions)
    {
        return JsonSerializer.Serialize(suggestions, JsonOptions);
    }

    public static IReadOnlyList<CommentarySuggestion> ReadSuggestions(string json)
    {
        return JsonSerializer.Deserialize<List<CommentarySuggestion>>(json, JsonOptions) ?? [];
    }

    public static (CommentarySource Source, string? Model, IReadOnlyList<CommentarySuggestion> Suggestions) ResolveOrigin(
        ICommentaryDraftStore store,
        Guid? draftId,
        string text,
        StoredCommentary? existing,
        Guid scopeId,
        Guid userId,
        string currentModel)
    {
        if (draftId.HasValue)
        {
            var draft = store.Find(draftId.Value, scopeId, userId);
            if (draft is null) return (CommentarySource.AiEdited, currentModel, []);
            return (Hash(text) == draft.TextHash ? CommentarySource.Ai : CommentarySource.AiEdited, draft.Model, draft.Suggestions);
        }
        if (existing is null || existing.Source == CommentarySource.Manual) return (CommentarySource.Manual, null, []);
        var source = existing.Text == text ? existing.Source : CommentarySource.AiEdited;
        return (source, existing.ModelName, ReadSuggestions(existing.SuggestionsJson));
    }

    public static decimal? CheckedRate(decimal? rate, IReadOnlyCollection<decimal> allowed, decimal? fallback)
    {
        if (rate is null) return null;
        if (allowed.Any(value => Math.Abs(value - rate.Value) <= RateTolerance)) return rate;
        return fallback;
    }

    public static async Task<Dictionary<Guid, string>> LoadNamesAsync(SdsDbContext dbContext, IEnumerable<Guid?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        return await dbContext.Users.AsNoTracking().Where(user => wanted.Contains(user.Id)).ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);
    }

    public static string NameOf(Guid? id, IReadOnlyDictionary<Guid, string> names)
    {
        return id.HasValue && names.TryGetValue(id.Value, out var name) ? name : "-";
    }
}
