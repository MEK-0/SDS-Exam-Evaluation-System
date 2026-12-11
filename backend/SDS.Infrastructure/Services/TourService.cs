// Oturum sahibinin tanıtım turu tercihlerini yalnızca kendi kaydı üzerinde okur ve kaydeder.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Security;
using SDS.Application.Tour;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class TourService(SdsDbContext dbContext, ICurrentUser currentUser) : ITourService
{
    public async Task<TourPreferencesResponse?> GetAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (!userId.HasValue) return null;
        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == userId.Value, cancellationToken);
        return user is null ? null : ToResponse(user.TourDisabled, user.CompletedTours);
    }

    public async Task<TourPreferencesResponse?> SaveAsync(SaveTourPreferencesRequest request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Get().Id;
        if (!userId.HasValue) return null;
        var tours = Normalize(request.CompletedTours);
        var user = await dbContext.Users.FirstOrDefaultAsync(item => item.Id == userId.Value, cancellationToken);
        if (user is null) return null;
        user.TourDisabled = request.TourDisabled;
        user.CompletedTours = tours;
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToResponse(user.TourDisabled, user.CompletedTours);
    }

    private static List<string> Normalize(IEnumerable<string>? tours)
    {
        var cleaned = (tours ?? [])
            .Select(item => item?.Trim() ?? string.Empty)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (cleaned.Count > TourLimits.MaxTours)
        {
            throw new ArgumentException($"En fazla {TourLimits.MaxTours} tur kaydedilebilir.");
        }

        if (cleaned.Any(item => item.Length > TourLimits.MaxTourIdLength))
        {
            throw new ArgumentException($"Tur kimliği en fazla {TourLimits.MaxTourIdLength} karakter olabilir.");
        }

        return cleaned;
    }

    private static TourPreferencesResponse ToResponse(bool disabled, IEnumerable<string> tours)
    {
        return new TourPreferencesResponse(disabled, tours.ToList());
    }
}
