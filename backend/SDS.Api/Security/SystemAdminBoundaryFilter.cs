// Sistem Yöneticisi rolündeki kullanıcıları, AllowSystemAdmin ile işaretlenmeyen tüm uç noktalarda 403 ile durdurur.
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using SDS.Application.Common;
using SDS.Application.Security;

namespace SDS.Api.Security;

public sealed class SystemAdminBoundaryFilter : IAuthorizationFilter
{
    private const string Denied = "Sistem Yöneticisi akademik verilere erişemez.";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var isSystemAdmin = context.HttpContext.User.IsInRole(RoleNames.SystemAdmin);
        if (!isSystemAdmin) return;
        if (context.ActionDescriptor is not ControllerActionDescriptor descriptor) return;
        var allowed = descriptor.MethodInfo.IsDefined(typeof(AllowSystemAdminAttribute), true)
            || descriptor.ControllerTypeInfo.IsDefined(typeof(AllowSystemAdminAttribute), true);
        if (allowed) return;
        context.Result = new ObjectResult(ApiResponse<object>.Fail(Denied)) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
