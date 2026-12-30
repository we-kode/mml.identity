namespace Identity.Application.IdentityConstants.Devices;

/// <summary>
/// Error codes of the internal endpoints for clients.
/// </summary>
public static class ClientErrors
{
  /// <summary>
  /// The client does not exist. Tells a deleted client from a missing endpoint.
  /// </summary>
  public const string NotFound = "CLIENT_NOT_FOUND";
}
