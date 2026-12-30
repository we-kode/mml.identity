using Asp.Versioning;
using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Administration;
using Identity.Application.Models.Administration;
using Identity.Application.Services.Administration;
using Identity.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System.Threading.Tasks;

namespace Identity.Controllers.Administration;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/identity/internal/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Scopes.IdentityInternal)]
public class AdminInfoController(PermissionService permissionService, IIdentityRepository identityRepository, SessionService sessions) : ControllerBase
{
  /// <summary>
  /// Loads the effective permissions of an admin for other backend services.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <param name="sessionId">Id of the session of the request or null, if it is not known.</param>
  /// <returns><see cref="AdminPermissions"/>, empty if the user is no admin or the session was ended.</returns>
  /// <response code="404">If the user does not exist.</response>
  [HttpGet("{userId:long}/permissions")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<AdminPermissions>> Permissions(long userId, [FromQuery] string? sessionId = null)
  {
    if (!await identityRepository.UserExists(userId).ConfigureAwait(false))
    {
      return NotFound(AdminErrors.NotFound);
    }

    if (!string.IsNullOrEmpty(sessionId) && !await sessions.IsActive(userId, sessionId).ConfigureAwait(false))
    {
      return new AdminPermissions([], false);
    }

    return await permissionService.Get(userId).ConfigureAwait(false);
  }
}
