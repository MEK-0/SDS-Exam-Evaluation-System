// Hesabı olmayan koordinatörlerin listelenmesi ve hesap açma endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.Coordinators;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.Management)]
[Route("api/catalog/departments/{departmentId:guid}/coordinators")]
public sealed class CoordinatorsController(ICoordinatorAccountService accountService) : ControllerBase
{
    [HttpGet("missing")]
    public async Task<ActionResult<ApiResponse<IReadOnlyCollection<MissingCoordinatorResponse>>>> GetMissing(Guid departmentId, CancellationToken cancellationToken)
    {
        var response = await accountService.GetMissingAsync(departmentId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyCollection<MissingCoordinatorResponse>>.Ok(response));
    }

    [HttpPost("accounts")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<CreateCoordinatorAccountsResponse>>> CreateAccounts(
        Guid departmentId,
        CreateCoordinatorAccountsRequest request,
        CancellationToken cancellationToken)
    {
        var response = await accountService.CreateAccountsAsync(departmentId, request, cancellationToken);
        return Ok(ApiResponse<CreateCoordinatorAccountsResponse>.Ok(response, "Koordinatör hesapları işlendi."));
    }
}
