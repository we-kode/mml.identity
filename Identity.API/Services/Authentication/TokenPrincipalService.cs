using Identity.Application.Contracts.Administration;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.Services.Administration;
using Identity.Application.Utils;
using Identity.Extensions;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Scopes = Identity.Application.IdentityConstants.Scopes;

namespace Identity.Services.Authentication;

/// <summary>
/// Checks login requests and creates the principals, for which tokens are issued.
/// </summary>
public class TokenPrincipalService(IIdentityRepository identityRepository, IClientRepository clientRepository, SessionService sessions)
{
  /// <summary>
  /// Logs in an admin with name and password and creates a new session.
  /// </summary>
  /// <param name="request">The token request.</param>
  /// <returns>The principal or null, if the login fails.</returns>
  public async Task<ClaimsPrincipal?> LogInUser(OpenIddictRequest request)
  {
    if (string.IsNullOrEmpty(request.Username)
      || string.IsNullOrEmpty(request.Password)
      || !await identityRepository.Validate(request.Username, request.Password).ConfigureAwait(false))
    {
      return null;
    }

    var user = await identityRepository.GetUser(request.Username).ConfigureAwait(false);
    var principal = CreatePrincipal(request, user.Id.ToString(), user.Name, user.IsAdmin ? Roles.Admin : null);
    var sessionId = await sessions.CreateSession(principal, request.ClientId, (string?)request.GetParameter(SessionService.DeviceInfo)).ConfigureAwait(false);
    if (sessionId != null)
    {
      principal.SetAuthorizationId(sessionId);
    }

    return principal;
  }

  /// <summary>
  /// Checks whether the admin of a refresh token may still log in.
  /// </summary>
  /// <param name="principal">The principal of the refresh token.</param>
  /// <returns>The principal or null, if the admin does not exist anymore or has to change the password first.</returns>
  public async Task<ClaimsPrincipal?> Refresh(ClaimsPrincipal? principal)
  {
    if (principal == null || !principal.TryGetUserId(out var userId))
    {
      throw new InvalidOperationException();
    }

    return await identityRepository.IsActive(userId).ConfigureAwait(false) ? principal : null;
  }

  /// <summary>
  /// Logs in a backend service with its secret or a registered client with its signature.
  /// </summary>
  /// <param name="request">The token request.</param>
  /// <returns>The principal or null, if the login fails.</returns>
  public ClaimsPrincipal? LogInClient(OpenIddictRequest request)
  {
    var clientId = request.ClientId!;
    if (!clientRepository.IsApiClient(clientId, request.ClientSecret ?? string.Empty) && !IsSignedByClient(request))
    {
      return null;
    }

    clientRepository.UpdateTokenRequestDate(clientId);
    return CreatePrincipal(request, clientId, null, Roles.Client);
  }

  private bool IsSignedByClient(OpenIddictRequest request)
  {
    if (string.IsNullOrEmpty(request.CodeChallenge))
    {
      return false;
    }

    var publicKey = clientRepository.GetPublicKey(request.ClientId!);
    return !string.IsNullOrEmpty(publicKey) && ClientSignature.IsValid(request.ClientId, request.ClientSecret, request.CodeChallenge, publicKey);
  }

  private static ClaimsPrincipal CreatePrincipal(OpenIddictRequest request, string subject, string? name, string? role)
  {
    var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Claims.Name, Claims.Role);
    identity.SetClaim(Claims.Subject, subject);
    identity.SetClaim(Claims.Name, name);
    identity.SetClaim(Claims.Role, role);

    var principal = new ClaimsPrincipal(identity);
    var instance = Env.INSTANCE.ToLower();
    principal.SetScopes(request.GetScopes());
    principal.SetResources($"{Scopes.MediaService}/{instance}", $"{Scopes.IdentityService}/{instance}");
    principal.SetDestinations(static claim => claim.Type == Claims.Name && claim.Subject!.HasScope(OpenIddictConstants.Scopes.Profile)
      ? [Destinations.AccessToken, Destinations.IdentityToken]
      : [Destinations.AccessToken]);
    return principal;
  }
}
