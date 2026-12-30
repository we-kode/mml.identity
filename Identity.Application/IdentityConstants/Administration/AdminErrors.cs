namespace Identity.Application.IdentityConstants.Administration;

/// <summary>
/// Error codes of the internal endpoints for admins.
/// </summary>
public static class AdminErrors
{
  /// <summary>
  /// The admin does not exist. Tells a deleted admin from a missing endpoint.
  /// </summary>
  public const string NotFound = "ADMIN_NOT_FOUND";
}
