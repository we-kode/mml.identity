using System.Collections.Generic;
using System.Linq;

namespace Identity.Application.Models.Administration;

/// <summary>
/// The effective permissions of one admin, combined from all assigned roles.
/// </summary>
/// <param name="permissions">Granted permissions. Contains the full access value if any role has full access.</param>
/// <param name="isSuperadmin">Determines if the admin has the superadmin role.</param>
public class AdminPermissions(IReadOnlyCollection<string> permissions, bool isSuperadmin)
{
  /// <summary>
  /// Granted permissions.
  /// </summary>
  public IReadOnlyCollection<string> Permissions { get; } = permissions;

  /// <summary>
  /// Determines if the admin has the superadmin role.
  /// </summary>
  public bool IsSuperadmin { get; } = isSuperadmin;

  /// <summary>
  /// Determines if every permission is granted.
  /// </summary>
  /// <returns>True, if any role has full access.</returns>
  public bool HasFullAccess() => Permissions.Contains(IdentityConstants.Permissions.FullAccess);

  /// <summary>
  /// Determines if one of the given permissions is granted.
  /// </summary>
  /// <param name="anyOf">Permissions of which at least one is required.</param>
  /// <returns>True, if full access or one of the permissions is granted.</returns>
  public bool HasAny(params string[] anyOf)
  {
    if (HasFullAccess())
    {
      return true;
    }

    foreach (var permission in anyOf)
    {
      if (Permissions.Contains(permission))
      {
        return true;
      }
    }

    return false;
  }

  /// <summary>
  /// Determines if every permission of another admin is granted.
  /// </summary>
  /// <param name="other">Permissions of the other admin.</param>
  /// <returns>True, if the other admin has no permission beyond these.</returns>
  public bool Covers(AdminPermissions other) => HasAll(other.Permissions);

  /// <summary>
  /// Determines if all of the given permissions are granted.
  /// </summary>
  /// <param name="required">The required permissions.</param>
  /// <returns>True, if full access or each of the permissions is granted.</returns>
  public bool HasAll(IEnumerable<string> required) => HasFullAccess() || required.All(Permissions.Contains);
}
