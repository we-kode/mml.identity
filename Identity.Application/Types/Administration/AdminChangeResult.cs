namespace Identity.Application.Types.Administration;

/// <summary>
/// Result of a change to admins or roles that is subject to the superadmin rules.
/// </summary>
public enum AdminChangeResult
{
  /// <summary>
  /// The change is allowed or was applied.
  /// </summary>
  Success,

  /// <summary>
  /// The admin or role does not exist.
  /// </summary>
  NotFound,

  /// <summary>
  /// Admins cannot delete their own account.
  /// </summary>
  SelfDelete,

  /// <summary>
  /// Admins cannot change their own roles, only superadmins can change the permissions of a role they have.
  /// </summary>
  OwnRoles,

  /// <summary>
  /// The change would remove the last superadmin.
  /// </summary>
  LastSuperadmin,

  /// <summary>
  /// Only superadmins can grant full access or change admins and roles with full access.
  /// </summary>
  SuperadminRequired,

  /// <summary>
  /// The superadmin role can neither be changed nor deleted.
  /// </summary>
  RoleProtected,

  /// <summary>
  /// A role to be assigned does not exist.
  /// </summary>
  InvalidRole,

  /// <summary>
  /// The admin lacks the permission for the change.
  /// </summary>
  Forbidden,

  /// <summary>
  /// Another admin has the name already.
  /// </summary>
  NameExists,

  /// <summary>
  /// Admins change their own password with the current one instead of resetting it.
  /// </summary>
  OwnPassword,

  /// <summary>
  /// The admin to be changed has permissions, which the acting admin lacks.
  /// </summary>
  MorePermissions,

  /// <summary>
  /// The role to be granted has permissions, which the acting admin lacks.
  /// </summary>
  MissingPermissions,

  /// <summary>
  /// The code of the device has to be confirmed first.
  /// </summary>
  ConfirmationRequired,

  /// <summary>
  /// The entered code is not the one of the device.
  /// </summary>
  WrongCode,

  /// <summary>
  /// The device was deleted after too many wrong codes.
  /// </summary>
  ClientRejected,
}
