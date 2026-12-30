using System.Collections.Generic;

namespace Identity.Application.Models.Administration
{
  /// <summary>
  /// Represents one admin role with its granted permissions.
  /// </summary>
  /// <param name="id">Id of the role.</param>
  /// <param name="name">Name of the role.</param>
  /// <param name="permissions">Granted permissions. Contains only the full access value if the role has full access.</param>
  /// <param name="isProtected">Determines if the role is the protected superadmin role.</param>
  public class Role(long id, string name, IList<string> permissions, bool isProtected)
  {
    /// <summary>
    /// Id of the role.
    /// </summary>
    public long Id { get; } = id;

    /// <summary>
    /// Name of the role.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Granted permissions.
    /// </summary>
    public IList<string> Permissions { get; } = permissions;

    /// <summary>
    /// Determines if the role grants every permission.
    /// </summary>
    public bool IsFullAccess => Permissions.Contains(IdentityConstants.Permissions.FullAccess);

    /// <summary>
    /// Determines if the role is the superadmin role, which can neither be changed nor deleted.
    /// </summary>
    public bool IsProtected { get; } = isProtected;
  }
}
