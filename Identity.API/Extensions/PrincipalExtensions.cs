using OpenIddict.Abstractions;
using System.Security.Claims;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Identity.Extensions;

/// <summary>
/// Reads the ids of admins and clients from the access token.
/// </summary>
public static class PrincipalExtensions
{
  /// <summary>
  /// Reads the id of the authenticated admin.
  /// </summary>
  /// <param name="principal">The authenticated principal.</param>
  /// <param name="id">Id of the admin.</param>
  /// <returns>False, if the principal is no admin.</returns>
  public static bool TryGetUserId(this ClaimsPrincipal principal, out long id) => long.TryParse(principal.GetClaim(Claims.Subject), out id);

  /// <summary>
  /// Reads the id of the authenticated client.
  /// </summary>
  /// <param name="principal">The authenticated principal.</param>
  /// <returns>The id or an empty string, if the token contains none.</returns>
  public static string GetClientId(this ClaimsPrincipal principal) => principal.GetClaim(Claims.Subject) ?? string.Empty;
}
