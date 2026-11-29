// Tüm controller eylemlerinin yalnızca açıkça listelenen anonim uçlar dışında yetkilendirme istediğini yansıma ile doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using SDS.Api.Controllers;
using Xunit;

namespace SDS.Tests;

public sealed class ControllerAuthorizationTests
{
    private static readonly IReadOnlySet<string> AnonymousActions = new HashSet<string>
    {
        "AuthController.Login",
        "AuthController.ForgotPassword",
        "HealthController.Get"
    };

    [Fact]
    public void T1_AllControllerActionsRequireAuthorization()
    {
        var anonymous = new List<string>();
        foreach (var action in GetActions())
        {
            var controller = action.DeclaringType!;
            var allowsAnonymous = action.GetCustomAttribute<AllowAnonymousAttribute>() is not null
                || controller.GetCustomAttribute<AllowAnonymousAttribute>() is not null;
            var requiresAuthorization = action.GetCustomAttributes<AuthorizeAttribute>().Any()
                || controller.GetCustomAttributes<AuthorizeAttribute>().Any();
            if (allowsAnonymous || !requiresAuthorization) anonymous.Add($"{controller.Name}.{action.Name}");
        }

        Assert.Equal(AnonymousActions.OrderBy(item => item), anonymous.OrderBy(item => item));
    }

    [Fact]
    public void T1_ControllerReflectionFindsEveryController()
    {
        var controllers = typeof(AuthController).Assembly.GetTypes().Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract).ToList();

        Assert.True(controllers.Count >= 6);
        Assert.True(GetActions().Count() >= 40);
    }

    private static IEnumerable<MethodInfo> GetActions()
    {
        return typeof(AuthController).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any());
    }
}
