// Kullanıcının tanıtım turu tercihlerini taşıyan istek/yanıt modelleri ve servis arayüzünü tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.Tour;

public static class TourLimits
{
    public const int MaxTours = 100;
    public const int MaxTourIdLength = 64;
}

public sealed class SaveTourPreferencesRequest
{
    public bool TourDisabled { get; set; }
    [Required] public List<string> CompletedTours { get; set; } = new();
}

public sealed record TourPreferencesResponse(bool TourDisabled, IReadOnlyList<string> CompletedTours);

public interface ITourService
{
    Task<TourPreferencesResponse?> GetAsync(CancellationToken cancellationToken);
    Task<TourPreferencesResponse?> SaveAsync(SaveTourPreferencesRequest request, CancellationToken cancellationToken);
}
