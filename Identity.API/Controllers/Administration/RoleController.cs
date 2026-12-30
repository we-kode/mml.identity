using Asp.Versioning;
using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Services.Administration;
using Identity.Application.Types.Administration;
using Identity.Authorization;
using Identity.Contracts.Administration;
using Identity.Extensions;
using Identity.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Controllers.Administration
{
  [ApiController]
  [ApiVersion("1.0")]
  [Route("api/v{version:apiVersion}/identity/[controller]")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public class RoleController(
    IRoleRepository repository,
    AdminRoleService service,
    PermissionService permissionService,
    IStringLocalizer<ValidationMessages> localizer) : ControllerBase
  {
    /// <summary>
    /// Loads a list of admin roles. The superadmin role is listed first.
    /// </summary>
    /// <param name="filter">Roles will be filtered by given string.</param>
    /// <param name="skip">Offset of the list.</param>
    /// <param name="take">Size of chunk to be loaded, -1 for all.</param>
    /// <returns><see cref="AdminRoles"/></returns>
    [HttpGet()]
    [RequirePermission(Permissions.RoleManagement.View, Permissions.Admins.View, Permissions.Admins.AssignRoles)]
    public ActionResult<AdminRoles> List([FromQuery] string? filter, [FromQuery] int skip = Application.IdentityConstants.List.Skip, [FromQuery] int take = Application.IdentityConstants.List.Take)
    {
      return repository.ListRoles(filter, skip, take);
    }

    /// <summary>
    /// Loads all permissions that can be granted and the permissions they require. The area of a permission is the part before its last dot.
    /// </summary>
    /// <returns>The permissions in display order.</returns>
    [HttpGet("catalog")]
    [RequirePermission(Permissions.RoleManagement.View)]
    public ActionResult<IEnumerable<PermissionInfo>> Catalog()
    {
      return Ok(Permissions.All.Select(p => new PermissionInfo(p, Permissions.Requirements(p))));
    }

    /// <summary>
    /// Loads one admin role.
    /// </summary>
    /// <param name="id">Id of the role.</param>
    /// <returns><see cref="Role"/></returns>
    /// <response code="404">If the role does not exist.</response>
    [HttpGet("{id:long}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [RequirePermission(Permissions.RoleManagement.View)]
    public async Task<ActionResult<Role>> Get(long id)
    {
      var role = await repository.GetRole(id).ConfigureAwait(false);
      return role == null ? NotFound() : role;
    }

    /// <summary>
    /// Creates an admin role. Permissions required by the given ones are granted, too.
    /// </summary>
    /// <param name="request">Name and permissions of the role.</param>
    /// <response code="400">If the name exists already or a permission is unknown.</response>
    /// <response code="403">SUPERADMIN_REQUIRED, if full access is granted by an admin who is no superadmin.</response>
    [HttpPost()]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [RequirePermission(Permissions.RoleManagement.Create)]
    public async Task<IActionResult> Create([FromBody] RoleRequest request)
    {
      if (!await Validate(request, null).ConfigureAwait(false))
      {
        return ValidationProblem();
      }

      var actor = await permissionService.Get(HttpContext.User).ConfigureAwait(false);
      var role = await service.CreateRole(actor, request.Name.Trim(), Normalize(request.Permissions)).ConfigureAwait(false);
      if (role == null)
      {
        return AdminChangeResult.SuperadminRequired.ToActionResult();
      }

      return Created($"/role/{role.Id}", role);
    }

    /// <summary>
    /// Updates name and permissions of an admin role. Permissions required by the given ones are granted, too.
    /// Changes take effect immediately for all admins with the role.
    /// </summary>
    /// <param name="id">Id of the role.</param>
    /// <param name="request">New name and permissions.</param>
    /// <response code="400">If the name exists already or a permission is unknown.</response>
    /// <response code="404">If the role does not exist.</response>
    /// <response code="403">SUPERADMIN_REQUIRED, if full access is granted or changed by an admin who is no superadmin.</response>
    /// <response code="409">ROLE_PROTECTED or OWN_ROLES, if the superadmin role or, without being a superadmin, an own role is changed.</response>
    [HttpPost("{id:long}")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [RequirePermission(Permissions.RoleManagement.Edit)]
    public async Task<IActionResult> Post(long id, [FromBody] RoleRequest request)
    {
      if (!await Validate(request, id).ConfigureAwait(false))
      {
        return ValidationProblem();
      }

      var actor = await permissionService.Get(HttpContext.User).ConfigureAwait(false);
      return (await service.UpdateRole(ActorId, actor, id, request.Name.Trim(), Normalize(request.Permissions)).ConfigureAwait(false)).ToActionResult();
    }

    /// <summary>
    /// Deletes admin roles and their assignments.
    /// </summary>
    /// <param name="ids">Ids of the roles to be deleted.</param>
    /// <response code="403">SUPERADMIN_REQUIRED, if a role with full access is deleted by an admin who is no superadmin.</response>
    /// <response code="409">ROLE_PROTECTED or OWN_ROLES, if the superadmin role or an own role is deleted.</response>
    [HttpPost("deleteList")]
    [RequirePermission(Permissions.RoleManagement.Delete)]
    public async Task<IActionResult> DeleteList([FromBody] ICollection<long> ids)
    {
      var actor = await permissionService.Get(HttpContext.User).ConfigureAwait(false);
      foreach (var id in ids)
      {
        var result = await service.DeleteRole(ActorId, actor, id).ConfigureAwait(false);
        if (result is not (AdminChangeResult.Success or AdminChangeResult.NotFound))
        {
          return result.ToActionResult();
        }
      }

      return Ok();
    }

    // The admin policy of the controller only accepts tokens of users, whose subject is their id.
    private long ActorId => long.Parse(HttpContext.User.GetClaim(OpenIddictConstants.Claims.Subject)!);

    private async Task<bool> Validate(RoleRequest request, long? id)
    {
      if (!string.IsNullOrWhiteSpace(request.Name) && await repository.RoleExists(request.Name, id).ConfigureAwait(false))
      {
        ModelState.AddModelError(nameof(RoleRequest.Name), localizer[nameof(ValidationMessages.Unique)]);
      }

      if (request.Permissions.Any(p => !Permissions.IsValid(p)))
      {
        ModelState.AddModelError(nameof(RoleRequest.Permissions), "Unknown permission.");
      }

      return ModelState.IsValid;
    }

    private static IEnumerable<string> Normalize(IEnumerable<string> permissions)
    {
      var granted = permissions.ToList();
      return granted.Contains(Permissions.FullAccess)
        ? [Permissions.FullAccess]
        : granted.SelectMany(p => Permissions.Requirements(p).Append(p)).Distinct();
    }
  }
}
