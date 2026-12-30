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
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Identity.Controllers.Administration
{
  [ApiController]
  [ApiVersion("1.0")]
  [Route("api/v{version:apiVersion}/[controller]/user")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public partial class IdentityController(
    ApplicationService service,
    AdminRoleService roleService,
    PermissionService permissionService,
    IIdentityRepository repository,
    IRoleRepository roleRepository,
    IStringLocalizer<ValidationMessages> localizer) : ControllerBase
  {
    private const int MaxSettingsLength = 16 * 1024;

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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
      {
        return NotFound();
      }

      var users = repository.ListUsers(id, filter, skip, take);
      var actor = await permissionService.Get(id).ConfigureAwait(false);
      var canDelete = actor.HasAny(Permissions.Admins.Delete);
      var fullAccessRoles = roleRepository.ListRoles(null, take: -1).Items.Where(role => role.IsFullAccess).Select(role => role.Id).ToHashSet();
      foreach (var user in users.Items)
      {
        user.IsDeletable = canDelete && user.Id != id && (actor.IsSuperadmin || !user.Roles.Any(role => fullAccessRoles.Contains(role.Id)));
      }

      return users;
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
      return await repository.GetUser(id).ConfigureAwait(false);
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var actorId))
      {
        return NotFound();
      }

      var actor = await permissionService.Get(actorId).ConfigureAwait(false);
      var targets = ids.Distinct().ToList();
      foreach (var id in targets)
      {
        var result = await roleService.CanDelete(actorId, actor, id).ConfigureAwait(false);
        if (result != AdminChangeResult.Success)
        {
          return result.ToActionResult();
        }
      }

      foreach (var id in targets)
      {
        if (!await service.DeleteUser(actorId, id).ConfigureAwait(false))
        {
          return AdminChangeResult.LastSuperadmin.ToActionResult();
        }
      }

      return Ok();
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var actorId))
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
        ModelState.AddModelError(
          nameof(UserCreationRequest.Name),
          localizer[nameof(ValidationMessages.Unique)]
        );
      }

      if (string.IsNullOrEmpty(request.Password))
      {
        ModelState.AddModelError(
          nameof(UserCreationRequest.Password),
          localizer[nameof(ValidationMessages.Empty)]
        );
      }

      if (!ModelState.IsValid)
      {
        return ValidationProblem();
      }

      var user = await service.Create(request.Name, request.Password!).ConfigureAwait(false);
      if (request.Roles?.Count > 0)
      {
        var result = await roleService.SetUserRoles(actorId, actor, user.Id, request.Roles).ConfigureAwait(false);
        if (result != AdminChangeResult.Success)
        {
          await service.DeleteUser(actorId, user.Id).ConfigureAwait(false);
          return result.ToActionResult();
        }
      }

      return Created($"/user/{user.Id}", await repository.GetUser(user.Id).ConfigureAwait(false));
    }

    /// <summary>
    /// Updates user
    /// </summary>
    /// <param name="id">The id of user to be changed</param>
    /// <param name="request">New information to store.</param>
    /// <response code="403">If the admin lacks the permission for a change or SUPERADMIN_REQUIRED.</response>
    /// <response code="409">OWN_ROLES or LAST_SUPERADMIN, if roles cannot be changed.</response>
    [HttpPost("{id:long}")]
    [ServiceFilter(typeof(UserExistsFilter))]
    [RequirePermission(Permissions.Admins.Edit, Permissions.Admins.AssignRoles)]
    public async Task<IActionResult> Post(long id, [FromBody] UserCreationRequest request)
    {
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var actorId))
      {
        return NotFound();
      }

      var actor = await permissionService.Get(actorId).ConfigureAwait(false);
      var current = await repository.GetUser(id).ConfigureAwait(false);
      var changesUser = current.Name != request.Name || !string.IsNullOrEmpty(request.Password);
      var changesRoles = request.Roles != null && !request.Roles.ToHashSet().SetEquals(current.Roles.Select(r => r.Id));
      if ((changesUser && !actor.HasAny(Permissions.Admins.Edit)) || (changesRoles && !actor.HasAny(Permissions.Admins.AssignRoles)))
      {
        return Forbid();
      }

      if ((changesUser || changesRoles) && id != actorId)
      {
        var manage = await roleService.CanManage(actor, id).ConfigureAwait(false);
        if (manage != AdminChangeResult.Success)
        {
          return manage.ToActionResult();
        }
      }

      if (await repository.UserExists(request.Name, id).ConfigureAwait(false))
      {
        ModelState.AddModelError(
          nameof(UserCreationRequest.Name),
          localizer[nameof(ValidationMessages.Unique)]
        );
      }

      if (!ModelState.IsValid)
      {
        return ValidationProblem();
      }

      if (changesRoles)
      {
        var result = await roleService.SetUserRoles(actorId, actor, id, request.Roles!).ConfigureAwait(false);
        if (result != AdminChangeResult.Success)
        {
          return result.ToActionResult();
        }
      }

      if (changesUser)
      {
        await service.UpdateUser(id, request.Name, request.Password).ConfigureAwait(false);
      }

      return Ok();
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
      var id = HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject);
      if (string.IsNullOrEmpty(id))
      {
        return BadRequest("INVALID_ID");
      }
      var isUpdated = await service.Update(long.Parse(id), request.Name, request.OldPassword, request.NewPassword).ConfigureAwait(false);
      if (!isUpdated)
      {
        return BadRequest("USER_UPDATE_FAILED");
      }
      return Ok();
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
      {
        return NotFound();
      }

      return Ok(await service.ListSessions(id, HttpContext.User.GetAuthorizationId()).ConfigureAwait(false));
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id)
        || !await service.RevokeSession(id, sessionId).ConfigureAwait(false))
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
      {
        return NotFound();
      }

      await service.RevokeTokens(id).ConfigureAwait(false);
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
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
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
      {
        return NotFound();
      }

      var payload = settings.GetRawText();
      if (settings.ValueKind != JsonValueKind.Object
        || payload.Length > MaxSettingsLength
        || settings.EnumerateObject().Any(p => !SettingKey().IsMatch(p.Name) || p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array))
      {
        return BadRequest("INVALID_SETTINGS");
      }

      await repository.SaveSettings(id, payload).ConfigureAwait(false);
      return Ok();
    }

    /// <summary>
    /// Removes the personal settings of the current admin.
    /// </summary>
    [HttpDelete("settings")]
    public async Task<IActionResult> DeleteSettings()
    {
      if (!long.TryParse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject), out var id))
      {
        return NotFound();
      }

      await repository.DeleteSettings(id).ConfigureAwait(false);
      return Ok();
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex SettingKey();
  }
}
