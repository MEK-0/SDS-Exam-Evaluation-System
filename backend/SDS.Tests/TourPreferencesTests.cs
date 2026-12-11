// Tanıtım turu tercihlerinin varsayılanını, yalnız kendi kaydına erişimini, sınırlarını ve yetki işaretlerini doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.Security;
using SDS.Application.Tour;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class TourPreferencesTests
{
    private static SaveTourPreferencesRequest Request(bool disabled, params string[] tours)
    {
        return new SaveTourPreferencesRequest { TourDisabled = disabled, CompletedTours = tours.ToList() };
    }

    [Fact]
    public async Task Tour1_NewUserHasDefaultPreferences()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = new TourService(fixture.Context, fixture.User(AccessRole.Responsible));

        var response = await service.GetAsync(CancellationToken.None);

        Assert.NotNull(response);
        Assert.False(response!.TourDisabled);
        Assert.Empty(response.CompletedTours);
    }

    [Fact]
    public async Task Tour2_SavedPreferencesAreReadBackAndPersisted()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = new TourService(fixture.Context, fixture.User(AccessRole.Responsible));

        await service.SaveAsync(Request(true, "welcome-instructor", "page-course"), CancellationToken.None);
        fixture.Context.ChangeTracker.Clear();
        var response = await service.GetAsync(CancellationToken.None);

        Assert.True(response!.TourDisabled);
        Assert.Equal(["welcome-instructor", "page-course"], response.CompletedTours);
    }

    [Fact]
    public async Task Tour3_UserCannotReadOrChangeAnotherUsersPreferences()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var owner = new TourService(fixture.Context, fixture.User(AccessRole.Responsible));
        var other = new TourService(fixture.Context, fixture.User(AccessRole.Assistant));

        await owner.SaveAsync(Request(true, "welcome-instructor"), CancellationToken.None);
        var otherBefore = await other.GetAsync(CancellationToken.None);
        await other.SaveAsync(Request(false), CancellationToken.None);
        fixture.Context.ChangeTracker.Clear();
        var ownerAfter = await owner.GetAsync(CancellationToken.None);

        Assert.False(otherBefore!.TourDisabled);
        Assert.Empty(otherBefore.CompletedTours);
        Assert.True(ownerAfter!.TourDisabled);
        Assert.Equal(["welcome-instructor"], ownerAfter.CompletedTours);
    }

    [Fact]
    public async Task Tour4_UnknownOrAnonymousUserGetsNull()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var anonymous = new TourService(fixture.Context, new StaleClaimUserOrNone(null));
        var missing = new TourService(fixture.Context, new StaleClaimUserOrNone(Guid.NewGuid()));

        Assert.Null(await anonymous.GetAsync(CancellationToken.None));
        Assert.Null(await anonymous.SaveAsync(Request(false), CancellationToken.None));
        Assert.Null(await missing.GetAsync(CancellationToken.None));
        Assert.Null(await missing.SaveAsync(Request(false), CancellationToken.None));
    }

    [Fact]
    public async Task Tour5_IdsAreTrimmedDeduplicatedAndLimited()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var service = new TourService(fixture.Context, fixture.User(AccessRole.Responsible));

        var saved = await service.SaveAsync(Request(false, " a ", "a", "", "b"), CancellationToken.None);
        var tooMany = Enumerable.Range(0, TourLimits.MaxTours + 1).Select(index => $"tour-{index}").ToArray();
        var tooLong = new string('x', TourLimits.MaxTourIdLength + 1);

        Assert.Equal(["a", "b"], saved!.CompletedTours);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(Request(false, tooMany), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(Request(false, tooLong), CancellationToken.None));
    }

    [Fact]
    public void Tour6_ControllerRequiresAuthorizationAndAllowsSystemAdmin()
    {
        var type = typeof(MeController);

        Assert.NotEmpty(type.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Empty(type.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.NotNull(type.GetCustomAttribute<AllowSystemAdminAttribute>());
        Assert.All(type.GetMethods().Where(method => method.DeclaringType == type), method => Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>()));
    }

    private sealed class StaleClaimUserOrNone(Guid? id) : ICurrentUser
    {
        public CurrentUser Get() => new(id, null, []);
    }
}
