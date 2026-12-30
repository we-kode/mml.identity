using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Types.Administration;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Application.Services.Administration;

/// <summary>
/// Changes admin roles and role assignments while enforcing the superadmin rules.
/// </summary>
public class AdminRoleService(IRoleRepository roleRepository)
{
  /// <summary>
  /// Checks whether an admin may change name, password or roles of another admin.
  /// </summary>
  /// <param name="actor">Permissions of the admin who performs the change.</param>
  /// <param name="targetUserId">Id of the admin to be changed.</param>
  /// <returns><see cref="AdminChangeResult.SuperadminRequired"/> if the target has full access and the actor is no superadmin.</returns>
  public async Task<AdminChangeResult> CanManage(AdminPermissions actor, long targetUserId)
  {
    if (actor.IsSuperadmin)
    {
      return AdminChangeResult.Success;
    }

    var target = await roleRepository.GetPermissions(targetUserId).ConfigureAwait(false);
    return target.HasFullAccess() ? AdminChangeResult.SuperadminRequired : AdminChangeResult.Success;
  }

  /// <summary>
  /// Checks whether an admin may reset the password of another admin. As the one-time password allows to log in as the other
  /// admin, it must not lead to further permissions.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who resets the password.</param>
  /// <param name="actor">Permissions of the admin who resets the password.</param>
  /// <param name="targetUserId">Id of the admin whose password is reset.</param>
  /// <returns>The result of the check.</returns>
  public async Task<AdminChangeResult> CanResetPassword(long actorUserId, AdminPermissions actor, long targetUserId)
  {
    if (!actor.HasAny(Permissions.Admins.ResetPassword))
    {
      return AdminChangeResult.Forbidden;
    }

    if (actorUserId == targetUserId)
    {
      return AdminChangeResult.OwnPassword;
    }

    var manage = await CanManage(actor, targetUserId).ConfigureAwait(false);
    if (manage != AdminChangeResult.Success)
    {
      return manage;
    }

    var target = await roleRepository.GetPermissions(targetUserId).ConfigureAwait(false);
    return actor.Covers(target) ? AdminChangeResult.Success : AdminChangeResult.MorePermissions;
  }

  /// <summary>
  /// Checks whether an admin may delete another admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who deletes.</param>
  /// <param name="actor">Permissions of the admin who deletes.</param>
  /// <param name="targetUserId">Id of the admin to be deleted.</param>
  /// <returns>The result of the check.</returns>
  public async Task<AdminChangeResult> CanDelete(long actorUserId, AdminPermissions actor, long targetUserId)
  {
    if (actorUserId == targetUserId)
    {
      return AdminChangeResult.SelfDelete;
    }

    return await CanManage(actor, targetUserId).ConfigureAwait(false);
  }

  /// <summary>
  /// Replaces the roles of an admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who changes the roles.</param>
  /// <param name="actor">Permissions of the admin who changes the roles.</param>
  /// <param name="targetUserId">Id of the admin whose roles change.</param>
  /// <param name="roleIds">Ids of the roles to be assigned.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> SetUserRoles(long actorUserId, AdminPermissions actor, long targetUserId, IEnumerable<long> roleIds)
  {
    var newIds = roleIds.Distinct().ToHashSet();
    var currentIds = (await roleRepository.GetUserRoles(targetUserId).ConfigureAwait(false)).Select(r => r.Id).ToHashSet();
    if (newIds.SetEquals(currentIds))
    {
      return AdminChangeResult.Success;
    }

    if (actorUserId == targetUserId)
    {
      return AdminChangeResult.OwnRoles;
    }

    foreach (var id in newIds)
    {
      var role = await roleRepository.GetRole(id).ConfigureAwait(false);
      if (role == null)
      {
        return AdminChangeResult.InvalidRole;
      }

      if (role.IsFullAccess && !actor.IsSuperadmin)
      {
        return AdminChangeResult.SuperadminRequired;
      }

      if (!currentIds.Contains(id) && !actor.HasAll(role.Permissions))
      {
        return AdminChangeResult.MissingPermissions;
      }
    }

    var manage = await CanManage(actor, targetUserId).ConfigureAwait(false);
    if (manage != AdminChangeResult.Success)
    {
      return manage;
    }

    return await roleRepository.SetUserRoles(targetUserId, newIds).ConfigureAwait(false)
      ? AdminChangeResult.Success
      : AdminChangeResult.LastSuperadmin;
  }

  /// <summary>
  /// Creates a role.
  /// </summary>
  /// <param name="actor">Permissions of the admin who creates the role.</param>
  /// <param name="name">Name of the role.</param>
  /// <param name="permissions">Permissions to be granted.</param>
  /// <returns>The created role or null, if full access is granted by an admin who is no superadmin.</returns>
  public async Task<(AdminChangeResult Result, Role? Role)> CreateRole(AdminPermissions actor, string name, IEnumerable<string> permissions)
  {
    var granted = permissions.ToList();
    if (granted.Contains(Permissions.FullAccess) && !actor.IsSuperadmin)
    {
      return (AdminChangeResult.SuperadminRequired, null);
    }

    return actor.HasAll(granted)
      ? (AdminChangeResult.Success, await roleRepository.CreateRole(name, granted).ConfigureAwait(false))
      : (AdminChangeResult.MissingPermissions, null);
  }

  /// <summary>
  /// Updates name and permissions of a role.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who changes the role.</param>
  /// <param name="actor">Permissions of the admin who changes the role.</param>
  /// <param name="id">Id of the role.</param>
  /// <param name="name">New name.</param>
  /// <param name="permissions">New permissions.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> UpdateRole(long actorUserId, AdminPermissions actor, long id, string name, IEnumerable<string> permissions)
  {
    var granted = permissions.ToList();
    var result = await CanChangeRole(actorUserId, actor, id).ConfigureAwait(false);
    if (result != AdminChangeResult.Success)
    {
      return result;
    }

    if (granted.Contains(Permissions.FullAccess) && !actor.IsSuperadmin)
    {
      return AdminChangeResult.SuperadminRequired;
    }

    var current = await roleRepository.GetRole(id).ConfigureAwait(false);
    if (!actor.HasAll(granted.Except(current?.Permissions ?? [])))
    {
      return AdminChangeResult.MissingPermissions;
    }

    await roleRepository.UpdateRole(id, name, granted).ConfigureAwait(false);
    return AdminChangeResult.Success;
  }

  /// <summary>
  /// Deletes a role and its assignments.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who deletes the role.</param>
  /// <param name="actor">Permissions of the admin who deletes the role.</param>
  /// <param name="id">Id of the role.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> DeleteRole(long actorUserId, AdminPermissions actor, long id)
  {
    var result = await CanChangeRole(actorUserId, actor, id).ConfigureAwait(false);
    if (result == AdminChangeResult.Success)
    {
      await roleRepository.DeleteRole(id).ConfigureAwait(false);
    }

    return result;
  }

  private async Task<AdminChangeResult> CanChangeRole(long actorUserId, AdminPermissions actor, long id)
  {
    var role = await roleRepository.GetRole(id).ConfigureAwait(false);
    if (role == null)
    {
      return AdminChangeResult.NotFound;
    }

    if (role.IsProtected)
    {
      return AdminChangeResult.RoleProtected;
    }

    if (actor.IsSuperadmin)
    {
      return AdminChangeResult.Success;
    }

    if (role.IsFullAccess)
    {
      return AdminChangeResult.SuperadminRequired;
    }

    var ownRoles = await roleRepository.GetUserRoles(actorUserId).ConfigureAwait(false);
    return ownRoles.Any(own => own.Id == id) ? AdminChangeResult.OwnRoles : AdminChangeResult.Success;
  }
}
