using Asp.Versioning;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System.Threading.Tasks;

namespace Identity.Controllers.Administration;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/identity/internal/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Scopes.IdentityInternal)]
public class AdminInfoController(PermissionService permissionService) : ControllerBase
{
  /// <summary>
  /// Loads the effective permissions of an admin for other backend services.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <returns><see cref="AdminPermissions"/>, empty if the user does not exist or is no admin.</returns>
  [HttpGet("{userId:long}/permissions")]
  public async Task<ActionResult<AdminPermissions>> Permissions(long userId)
  {
    return await permissionService.Get(userId).ConfigureAwait(false);
  }
}
