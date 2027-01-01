using System.Collections.Generic;

namespace Identity.Application.Models.Administration;

/// <summary>
/// Represents one user in the application.
/// </summary>
/// <remarks>
/// Creates an instance of one user.
/// </remarks>
/// <param name="id">Id of the user</param>
/// <param name="name">The username</param>
/// <param name="isAdmin">Determines if this user is an admin</param>
/// <param name="isConfirmed">Determines if user has confirmed account</param>
/// <param name="isDeletable">Determines if user can be deleted</param>
/// <param name="roles">Roles assigned to the user</param>
public class User(long id, string name, bool isAdmin, bool isConfirmed, bool isDeletable = true, IList<RoleReference>? roles = null)
{
  /// <summary>
  /// Id of the user
  /// </summary>
  public long Id { get; } = id;

  /// <summary>
  /// The username
  /// </summary>
  public string Name { get; } = name;

  /// <summary>
  /// Determines if this user is an admin
  /// </summary>
  public bool IsAdmin { get; } = isAdmin;

  /// <summary>
  /// Determines if user has confirmed account
  /// </summary>
  public bool IsConfirmed { get; } = isConfirmed;

  /// <summary>
  /// Determines if user can be deleted
  /// </summary>
  public bool IsDeletable { get; set; } = isDeletable;

  /// <summary>
  /// Determines if the acting admin may reset the password. Null, if it was not checked, e.g. in lists.
  /// </summary>
  public bool? CanResetPassword { get; set; }

  /// <summary>
  /// Roles assigned to the user
  /// </summary>
  public IList<RoleReference> Roles { get; } = roles ?? [];
}
