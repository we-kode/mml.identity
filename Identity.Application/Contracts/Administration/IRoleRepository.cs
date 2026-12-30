using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Identity.Application.Contracts.Administration
{
  /// <summary>
  /// Stores admin roles, their permissions and the role assignments of admins.
  /// </summary>
  public interface IRoleRepository
  {
    /// <summary>
    /// Creates the superadmin role once and assigns it to all admins existing at this time.
    /// </summary>
    Task EnsureSuperadmin();

    /// <summary>
    /// Loads a list of admin roles.
    /// </summary>
    /// <param name="filter">Roles will be filtered by given string.</param>
    /// <param name="skip">Offset of the list.</param>
    /// <param name="take">Size of chunk to be loaded, -1 for all.</param>
    /// <returns><see cref="AdminRoles"/></returns>
    AdminRoles ListRoles(string? filter, int skip = List.Skip, int take = List.Take);

    /// <summary>
    /// Loads one admin role.
    /// </summary>
    /// <param name="id">Id of the role.</param>
    /// <returns>The role or null if it does not exist or is not an admin role.</returns>
    Task<Role?> GetRole(long id);

    /// <summary>
    /// Determines if a role with the given name exists, ignoring the role with the given id.
    /// </summary>
    /// <param name="name">Name to check for.</param>
    /// <param name="id">Id of the role to ignore.</param>
    /// <returns>True, if another role with the name exists.</returns>
    Task<bool> RoleExists(string name, long? id = null);

    /// <summary>
    /// Creates a new admin role.
    /// </summary>
    /// <param name="name">Name of the role.</param>
    /// <param name="permissions">Permissions to be granted.</param>
    /// <returns>The created role.</returns>
    Task<Role> CreateRole(string name, IEnumerable<string> permissions);

    /// <summary>
    /// Updates name and permissions of an admin role.
    /// </summary>
    /// <param name="id">Id of the role.</param>
    /// <param name="name">New name of the role.</param>
    /// <param name="permissions">New permissions of the role.</param>
    Task UpdateRole(long id, string name, IEnumerable<string> permissions);

    /// <summary>
    /// Deletes an admin role and its assignments.
    /// </summary>
    /// <param name="id">Id of the role.</param>
    Task DeleteRole(long id);

    /// <summary>
    /// Loads the roles assigned to an admin.
    /// </summary>
    /// <param name="userId">Id of the admin.</param>
    /// <returns>The assigned roles.</returns>
    Task<IList<RoleReference>> GetUserRoles(long userId);

    /// <summary>
    /// Replaces the roles assigned to an admin.
    /// </summary>
    /// <param name="userId">Id of the admin.</param>
    /// <param name="roleIds">Ids of the admin roles to be assigned.</param>
    /// <returns>False, if nothing was changed, because the last superadmin would lose the superadmin role.</returns>
    Task<bool> SetUserRoles(long userId, IEnumerable<long> roleIds);

    /// <summary>
    /// Loads the effective permissions of an admin.
    /// </summary>
    /// <param name="userId">Id of the admin.</param>
    /// <returns>The permissions, empty if the user does not exist, is not an admin or has no roles.</returns>
    Task<AdminPermissions> GetPermissions(long userId);

    /// <summary>
    /// Counts the admins with the superadmin role.
    /// </summary>
    /// <returns>Number of superadmins.</returns>
    Task<int> CountSuperadmins();

    /// <summary>
    /// Loads the id of the superadmin role.
    /// </summary>
    /// <returns>The id of the superadmin role.</returns>
    Task<long> GetSuperadminRoleId();
  }
}
