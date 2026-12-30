using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Types.Administration;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Identity.Application.Services.Administration;

/// <summary>
/// Lists, creates, changes and deletes the accounts of admins.
/// </summary>
public class AdminAccountService(
  IIdentityRepository identityRepository,
  IRoleRepository roleRepository,
  AdminRoleService roleService,
  SessionService sessions)
{
  private const int OneTimePasswordLength = 16;

  // letters and digits, which cannot be mistaken for each other when the password is passed on
  private const string OneTimePasswordCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

  /// <summary>
  /// Loads a list of admins and marks those, which may be deleted by the acting admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who loads the list.</param>
  /// <param name="actor">Permissions of the admin who loads the list.</param>
  /// <param name="filter">Admins will be filtered by the given string.</param>
  /// <param name="skip">Offset of the list.</param>
  /// <param name="take">Size of the chunk to be loaded.</param>
  /// <returns><see cref="Users"/></returns>
  public Users List(long actorUserId, AdminPermissions actor, string? filter, int skip, int take)
  {
    var users = identityRepository.ListUsers(actorUserId, filter, skip, take);
    var canDelete = actor.HasAny(Permissions.Admins.Delete);
    var fullAccessRoles = roleRepository.ListRoles(null, take: -1).Items.Where(role => role.IsFullAccess).Select(role => role.Id).ToHashSet();
    foreach (var user in users.Items)
    {
      user.IsDeletable = canDelete && user.Id != actorUserId && (actor.IsSuperadmin || !user.Roles.Any(role => fullAccessRoles.Contains(role.Id)));
    }

    return users;
  }

  /// <summary>
  /// Loads an admin and marks whether the acting admin may reset the password.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who loads the account.</param>
  /// <param name="actor">Permissions of the admin who loads the account.</param>
  /// <param name="id">Id of the admin to be loaded.</param>
  /// <returns>The admin.</returns>
  public async Task<User> Get(long actorUserId, AdminPermissions actor, long id)
  {
    var user = await identityRepository.GetUser(id).ConfigureAwait(false);
    user.CanResetPassword = await roleService.CanResetPassword(actorUserId, actor, id).ConfigureAwait(false) == AdminChangeResult.Success;
    return user;
  }

  /// <summary>
  /// Creates an admin. No account is kept, if the roles cannot be assigned.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who creates the account.</param>
  /// <param name="actor">Permissions of the admin who creates the account.</param>
  /// <param name="name">Unique name of the new admin.</param>
  /// <param name="password">The initial password.</param>
  /// <param name="roleIds">Ids of the roles to be assigned or null, if none are assigned.</param>
  /// <returns>The result and, if successful, the created admin.</returns>
  public async Task<(AdminChangeResult Result, User? User)> Create(long actorUserId, AdminPermissions actor, string name, string password, IList<long>? roleIds)
  {
    var user = await identityRepository.CreateNewUser(name, password).ConfigureAwait(false);
    if (roleIds?.Count > 0)
    {
      var result = await roleService.SetUserRoles(actorUserId, actor, user.Id, roleIds).ConfigureAwait(false);
      if (result != AdminChangeResult.Success)
      {
        await Delete(user.Id).ConfigureAwait(false);
        return (result, null);
      }
    }

    return (AdminChangeResult.Success, await identityRepository.GetUser(user.Id).ConfigureAwait(false));
  }

  /// <summary>
  /// Changes name, password and roles of an existing admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who changes the account.</param>
  /// <param name="actor">Permissions of the admin who changes the account.</param>
  /// <param name="id">Id of the admin to be changed.</param>
  /// <param name="name">The new name.</param>
  /// <param name="password">The new initial password or null, if it is kept.</param>
  /// <param name="roleIds">Ids of the new roles or null, if they are kept.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> Update(long actorUserId, AdminPermissions actor, long id, string name, string? password, IList<long>? roleIds)
  {
    var current = await identityRepository.GetUser(id).ConfigureAwait(false);
    var changesName = current.Name != name;
    var changesPassword = !string.IsNullOrEmpty(password);
    var changesRoles = roleIds != null && !roleIds.ToHashSet().SetEquals(current.Roles.Select(r => r.Id));
    if ((changesName && !actor.HasAny(Permissions.Admins.Edit)) || (changesRoles && !actor.HasAny(Permissions.Admins.AssignRoles)))
    {
      return AdminChangeResult.Forbidden;
    }

    if ((changesName || changesRoles) && id != actorUserId)
    {
      var manage = await roleService.CanManage(actor, id).ConfigureAwait(false);
      if (manage != AdminChangeResult.Success)
      {
        return manage;
      }
    }

    if (changesPassword)
    {
      var reset = await roleService.CanResetPassword(actorUserId, actor, id).ConfigureAwait(false);
      if (reset != AdminChangeResult.Success)
      {
        return reset;
      }
    }

    if (await identityRepository.UserExists(name, id).ConfigureAwait(false))
    {
      return AdminChangeResult.NameExists;
    }

    if (changesRoles)
    {
      var result = await roleService.SetUserRoles(actorUserId, actor, id, roleIds!).ConfigureAwait(false);
      if (result != AdminChangeResult.Success)
      {
        return result;
      }
    }

    if (changesName)
    {
      await identityRepository.UpdateUserName(id, name).ConfigureAwait(false);
    }

    if (changesPassword)
    {
      await SetInitialPassword(id, password!).ConfigureAwait(false);
    }

    return AdminChangeResult.Success;
  }

  /// <summary>
  /// Replaces the password of another admin by a random one-time password, which has to be changed after the next login, and ends
  /// the sessions of this admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who resets the password.</param>
  /// <param name="actor">Permissions of the admin who resets the password.</param>
  /// <param name="id">Id of the admin whose password is reset.</param>
  /// <returns>The result and, if successful, the one-time password.</returns>
  public async Task<(AdminChangeResult Result, string? Password)> ResetPassword(long actorUserId, AdminPermissions actor, long id)
  {
    var result = await roleService.CanResetPassword(actorUserId, actor, id).ConfigureAwait(false);
    if (result != AdminChangeResult.Success)
    {
      return (result, null);
    }

    var password = RandomNumberGenerator.GetString(OneTimePasswordCharacters, OneTimePasswordLength);
    await SetInitialPassword(id, password).ConfigureAwait(false);
    return (AdminChangeResult.Success, password);
  }

  /// <summary>
  /// Changes name and password of the own account.
  /// </summary>
  /// <param name="id">Id of the admin.</param>
  /// <param name="name">The new name.</param>
  /// <param name="oldPassword">The current password or null, if the password is kept.</param>
  /// <param name="newPassword">The new password or null, if the password is kept.</param>
  /// <returns>False, if the password could not be changed or an initial or one-time password was kept.</returns>
  public async Task<bool> UpdateOwn(long id, string name, string? oldPassword, string? newPassword, string? sessionId)
  {
    if (!string.IsNullOrEmpty(newPassword) && newPassword == oldPassword && !await identityRepository.IsActive(id).ConfigureAwait(false))
    {
      return false;
    }

    await identityRepository.UpdateUserName(id, name).ConfigureAwait(false);
    if (string.IsNullOrEmpty(oldPassword) || string.IsNullOrEmpty(newPassword))
    {
      return true;
    }

    if (!await identityRepository.UpdateUserPassword(id, oldPassword, newPassword).ConfigureAwait(false))
    {
      return false;
    }

    await sessions.RevokeTokens(id, sessionId).ConfigureAwait(false);
    return true;
  }

  /// <summary>
  /// Deletes admins and ends their sessions. Nothing is deleted, if one of them must not be deleted by the acting admin.
  /// </summary>
  /// <param name="actorUserId">Id of the admin who deletes.</param>
  /// <param name="actor">Permissions of the admin who deletes.</param>
  /// <param name="ids">Ids of the admins to be deleted.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> Delete(long actorUserId, AdminPermissions actor, IEnumerable<long> ids)
  {
    var targets = ids.Distinct().ToList();
    foreach (var id in targets)
    {
      var result = await roleService.CanDelete(actorUserId, actor, id).ConfigureAwait(false);
      if (result != AdminChangeResult.Success)
      {
        return result;
      }
    }

    foreach (var id in targets)
    {
      if (!await Delete(id).ConfigureAwait(false))
      {
        return AdminChangeResult.LastSuperadmin;
      }
    }

    return AdminChangeResult.Success;
  }

  private async Task SetInitialPassword(long id, string password)
  {
    await identityRepository.ResetPassword(id, password).ConfigureAwait(false);
    await sessions.RevokeTokens(id).ConfigureAwait(false);
  }

  private async Task<bool> Delete(long id)
  {
    if (!await identityRepository.Delete(id).ConfigureAwait(false))
    {
      return false;
    }

    await sessions.RevokeTokens(id).ConfigureAwait(false);
    return true;
  }
}
