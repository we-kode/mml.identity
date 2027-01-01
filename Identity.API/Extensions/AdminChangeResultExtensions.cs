using Identity.Application.Types.Administration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Extensions;

/// <summary>
/// Maps <see cref="AdminChangeResult"/> values to HTTP responses.
/// </summary>
public static class AdminChangeResultExtensions
{
  /// <summary>
  /// Creates the HTTP response of a change result. Failures carry an error code as body.
  /// </summary>
  /// <param name="result">The result of the change.</param>
  /// <returns>The HTTP response.</returns>
  public static IActionResult ToActionResult(this AdminChangeResult result) => result switch
  {
    AdminChangeResult.Success => new OkResult(),
    AdminChangeResult.NotFound => new NotFoundResult(),
    AdminChangeResult.Forbidden => new ForbidResult(),
    AdminChangeResult.SuperadminRequired or AdminChangeResult.MorePermissions or AdminChangeResult.MissingPermissions => new ObjectResult(ErrorCode(result)) { StatusCode = StatusCodes.Status403Forbidden },
    AdminChangeResult.InvalidRole or AdminChangeResult.WrongCode => new BadRequestObjectResult(ErrorCode(result)),
    _ => new ConflictObjectResult(ErrorCode(result)),
  };

  /// <summary>
  /// Returns the error code of a change result, e.g. LAST_SUPERADMIN.
  /// </summary>
  /// <param name="result">The result of the change.</param>
  /// <returns>The error code.</returns>
  public static string ErrorCode(this AdminChangeResult result) => result switch
  {
    AdminChangeResult.SelfDelete => "SELF_DELETE",
    AdminChangeResult.OwnRoles => "OWN_ROLES",
    AdminChangeResult.LastSuperadmin => "LAST_SUPERADMIN",
    AdminChangeResult.SuperadminRequired => "SUPERADMIN_REQUIRED",
    AdminChangeResult.RoleProtected => "ROLE_PROTECTED",
    AdminChangeResult.InvalidRole => "INVALID_ROLE",
    AdminChangeResult.NotFound => "NOT_FOUND",
    AdminChangeResult.Forbidden => "FORBIDDEN",
    AdminChangeResult.NameExists => "NAME_EXISTS",
    AdminChangeResult.OwnPassword => "OWN_PASSWORD",
    AdminChangeResult.MorePermissions => "MORE_PERMISSIONS",
    AdminChangeResult.MissingPermissions => "MISSING_PERMISSIONS",
    AdminChangeResult.ConfirmationRequired => "CONFIRMATION_REQUIRED",
    AdminChangeResult.WrongCode => "WRONG_CODE",
    AdminChangeResult.ClientRejected => "CLIENT_REJECTED",
    _ => "SUCCESS",
  };
}
