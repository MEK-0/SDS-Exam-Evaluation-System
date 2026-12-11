// Oturum sahibinin kendi tercihlerini (tanıtım turu) sunan endpointleri içerir.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Security;
using SDS.Application.Tour;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[AllowSystemAdmin]
[Route("api/me")]
public sealed class MeController(ITourService tourService) : ControllerBase
{
    [HttpGet("tour")]
    public async Task<ActionResult<ApiResponse<TourPreferencesResponse>>> GetTour(CancellationToken cancellationToken)
    {
        var response = await tourService.GetAsync(cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TourPreferencesResponse>.Fail("Kullanıcı bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<TourPreferencesResponse>.Ok(response));
    }

    [HttpPut("tour")]
    [NotAuditedMutation("Yalnızca oturum sahibinin kendi arayüz tercihi; not, sonuç veya yetki üretmez.")]
    public async Task<ActionResult<ApiResponse<TourPreferencesResponse>>> SaveTour(SaveTourPreferencesRequest request, CancellationToken cancellationToken)
    {
        var response = await tourService.SaveAsync(request, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<TourPreferencesResponse>.Fail("Kullanıcı bulunamadı veya erişim yetkiniz yok."))
            : Ok(ApiResponse<TourPreferencesResponse>.Ok(response, "Tur tercihleri kaydedildi."));
    }
}
