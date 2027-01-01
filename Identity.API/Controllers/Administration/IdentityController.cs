using Asp.Versioning;
using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Services.Administration;
using Identity.Application.Types.Administration;
using Identity.Authorization;
using Identity.Contracts.Administration;
using Identity.Extensions;
using Identity.Filters;
using Identity.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace Identity.Controllers.Administration;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]/user")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
public class IdentityController(
  AdminAccountService accounts,
  SessionService sessions,
  PermissionService permissionService,
  IIdentityRepository repository,
  IStringLocalizer<ValidationMessages> localizer) : ControllerBase
{
  /// <summary>
  /// Loads a list of existing users.
  /// </summary>
  /// <param name="request">Filter request to filter the list of users</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Users"/></returns>
  /// <response code="404">If user does not exists</response>
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [HttpGet("list")]
  [RequirePermission(Permissions.Admins.View)]
  public async Task<ActionResult<Users>> List([FromQuery] string? filter, [FromQuery] int skip = Application.IdentityConstants.List.Skip, [FromQuery] int take = Application.IdentityConstants.List.Take)
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(id).ConfigureAwait(false);
    return accounts.List(id, actor, filter, skip, take);
  }

  /// <summary>
  /// Loads one existing user.
  /// </summary>
  /// <param name="id">id of the user to be loaded.</param>
  /// <returns><see cref="User"/> of given id</returns>
  /// <response code="404">If user does not exist.</response>
  [HttpGet("{id:long}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ServiceFilter(typeof(UserExistsFilter))]
  [RequirePermission(Permissions.Admins.View, Permissions.Admins.Edit)]
  public async Task<ActionResult<User>> Get(long id)
  {
    if (!User.TryGetUserId(out var actorId))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(actorId).ConfigureAwait(false);
    return await accounts.Get(actorId, actor, id).ConfigureAwait(false);
  }

  /// <summary>
  /// Deletes one existing user.
  /// </summary>
  /// <param name="id">id of the user to be removed.</param>
  /// <response code="404">If user does not exists</response>
  /// <response code="403">SUPERADMIN_REQUIRED, if a superadmin is deleted by an admin who is no superadmin.</response>
  /// <response code="409">SELF_DELETE or LAST_SUPERADMIN, if the own account or the last superadmin is deleted.</response>
  [HttpDelete("{id:long}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  [ServiceFilter(typeof(UserExistsFilter))]
  [RequirePermission(Permissions.Admins.Delete)]
  public Task<IActionResult> Delete(long id) => DeleteList([id]);

  /// <summary>
  /// Deletes a list of existing users.
  /// </summary>
  /// <param name="ids">ids of the users to be removed.</param>
  /// <response code="404">If the current user is unknown.</response>
  /// <response code="403">SUPERADMIN_REQUIRED, if an admin with full access is deleted by an admin who is no superadmin.</response>
  /// <response code="409">SELF_DELETE or LAST_SUPERADMIN.</response>
  [HttpPost("deleteList")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  [RequirePermission(Permissions.Admins.Delete)]
  public async Task<IActionResult> DeleteList([FromBody] IList<long> ids)
  {
    if (!User.TryGetUserId(out var actorId))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(actorId).ConfigureAwait(false);
    return (await accounts.Delete(actorId, actor, ids).ConfigureAwait(false)).ToActionResult();
  }

  /// <summary>
  /// Creates one user.
  /// </summary>
  /// <param name="request">User to be created.</param>
  /// <response code="400">If user exists already or the username is not a valid email.</response>
  /// <response code="403">If roles are assigned without the permission to assign roles.</response>
  [HttpPost("create")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [RequirePermission(Permissions.Admins.Create)]
  public async Task<IActionResult> Create([FromBody] UserCreationRequest request)
  {
    if (!User.TryGetUserId(out var actorId))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(actorId).ConfigureAwait(false);
    if (request.Roles?.Count > 0 && !actor.HasAny(Permissions.Admins.AssignRoles))
    {
      return Forbid();
    }

    if (await repository.UserExists(request.Name).ConfigureAwait(false))
    {
      AddNameExists();
    }

    if (string.IsNullOrEmpty(request.Password))
    {
      ModelState.AddModelError(nameof(UserCreationRequest.Password), localizer[nameof(ValidationMessages.Empty)]);
    }

    if (!ModelState.IsValid)
    {
      return ValidationProblem();
    }

    var (result, user) = await accounts.Create(actorId, actor, request.Name, request.Password!, request.Roles).ConfigureAwait(false);
    return user == null ? result.ToActionResult() : Created($"/user/{user.Id}", user);
  }

  /// <summary>
  /// Updates user
  /// </summary>
  /// <param name="id">The id of user to be changed</param>
  /// <param name="request">New information to store.</param>
  /// <response code="403">If the admin lacks the permission for a change, SUPERADMIN_REQUIRED or MORE_PERMISSIONS.</response>
  /// <response code="409">OWN_ROLES or LAST_SUPERADMIN, if roles cannot be changed, or OWN_PASSWORD.</response>
  [HttpPost("{id:long}")]
  [ServiceFilter(typeof(UserExistsFilter))]
  [RequirePermission(Permissions.Admins.Edit, Permissions.Admins.AssignRoles)]
  public async Task<IActionResult> Post(long id, [FromBody] UserCreationRequest request)
  {
    if (!User.TryGetUserId(out var actorId))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(actorId).ConfigureAwait(false);
    var result = await accounts.Update(actorId, actor, id, request.Name, request.Password, request.Roles).ConfigureAwait(false);
    if (result == AdminChangeResult.NameExists)
    {
      AddNameExists();
      return ValidationProblem();
    }

    return result.ToActionResult();
  }

  /// <summary>
  /// Replaces the password of another admin by a one-time password, which is returned only once.
  /// </summary>
  /// <param name="id">The id of the admin.</param>
  /// <returns><see cref="OneTimePassword"/></returns>
  /// <response code="403">If the admin lacks the permission, SUPERADMIN_REQUIRED or MORE_PERMISSIONS, if the other admin has permissions the current one lacks.</response>
  /// <response code="404">If user does not exist.</response>
  /// <response code="409">OWN_PASSWORD, if it is the own account.</response>
  [HttpPost("{id:long}/resetPassword")]
  [ProducesResponseType<OneTimePassword>(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
  [ServiceFilter(typeof(UserExistsFilter))]
  [RequirePermission(Permissions.Admins.ResetPassword)]
  public async Task<IActionResult> ResetPassword(long id)
  {
    if (!User.TryGetUserId(out var actorId))
    {
      return NotFound();
    }

    var actor = await permissionService.Get(actorId).ConfigureAwait(false);
    var (result, password) = await accounts.ResetPassword(actorId, actor, id).ConfigureAwait(false);
    return password == null ? result.ToActionResult() : Ok(new OneTimePassword(password));
  }

  /// <summary>
  /// Change own userinformation.
  /// </summary>
  /// <param name="request">New Userinformation to store.</param>
  /// <response code="400">If user does not exists already or user information are invalid.</response>
  [HttpPost()]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  public async Task<IActionResult> Post([FromBody] UserInformation request)
  {
    if (!User.TryGetUserId(out var id))
    {
      return BadRequest("INVALID_ID");
    }

    var isUpdated = await accounts.UpdateOwn(id, request.Name, request.OldPassword, request.NewPassword, User.GetAuthorizationId()).ConfigureAwait(false);
    return isUpdated ? Ok() : BadRequest("USER_UPDATE_FAILED");
  }

  /// <summary>
  /// Loads the active login sessions of the current user.
  /// </summary>
  /// <returns>List of <see cref="Session"/>, the most recently used first.</returns>
  /// <response code="404">If the current user is unknown.</response>
  [HttpGet("sessions")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<IList<Session>>> Sessions()
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    return Ok(await sessions.ListSessions(id, User.GetAuthorizationId()).ConfigureAwait(false));
  }

  /// <summary>
  /// Ends one login session of the current user.
  /// </summary>
  /// <param name="sessionId">Id of the session to be ended.</param>
  /// <response code="404">If the session does not exist for the current user.</response>
  [HttpDelete("sessions/{sessionId}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<IActionResult> DeleteSession(string sessionId)
  {
    if (!User.TryGetUserId(out var id)
      || !await sessions.RevokeSession(id, sessionId).ConfigureAwait(false))
    {
      return NotFound();
    }

    return Ok();
  }

  /// <summary>
  /// Ends all login sessions of the current user, including the current one.
  /// </summary>
  /// <response code="404">If the current user is unknown.</response>
  [HttpPost("sessions/revokeAll")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<IActionResult> RevokeAllSessions()
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    await sessions.RevokeTokens(id).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Loads the effective permissions of the current admin.
  /// </summary>
  /// <returns><see cref="AdminPermissions"/></returns>
  /// <response code="404">If the current user is unknown.</response>
  [HttpGet("permissions")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<ActionResult<AdminPermissions>> GetPermissions()
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    return await permissionService.Get(id).ConfigureAwait(false);
  }

  /// <summary>
  /// Loads the personal settings of the current admin.
  /// </summary>
  /// <returns>The settings as JSON object.</returns>
  /// <response code="204">If no settings are stored.</response>
  [HttpGet("settings")]
  [ProducesResponseType(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status204NoContent)]
  public async Task<IActionResult> Settings()
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    var payload = await repository.GetSettings(id).ConfigureAwait(false);
    return payload == null ? NoContent() : Content(payload, "application/json");
  }

  /// <summary>
  /// Stores the personal settings of the current admin, replacing the stored ones.
  /// </summary>
  /// <param name="settings">JSON object with simple values. Keys are letters, digits and underscores.</param>
  /// <response code="400">If the settings are no JSON object with simple values or are larger than 16 KB.</response>
  [HttpPut("settings")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  public async Task<IActionResult> SaveSettings([FromBody] JsonElement settings)
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    if (!settings.IsValidSettings())
    {
      return BadRequest("INVALID_SETTINGS");
    }

    await repository.SaveSettings(id, settings.GetRawText()).ConfigureAwait(false);
    return Ok();
  }

  /// <summary>
  /// Removes the personal settings of the current admin.
  /// </summary>
  [HttpDelete("settings")]
  public async Task<IActionResult> DeleteSettings()
  {
    if (!User.TryGetUserId(out var id))
    {
      return NotFound();
    }

    await repository.DeleteSettings(id).ConfigureAwait(false);
    return Ok();
  }

  private void AddNameExists() => ModelState.AddModelError(nameof(UserCreationRequest.Name), localizer[nameof(ValidationMessages.Unique)]);
}
