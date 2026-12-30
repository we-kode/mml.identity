using Identity.Application.Contracts.Administration;
using Identity.Application.Models.Administration;
using OpenIddict.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Identity.Application.Services.Administration;

/// <summary>
/// Creates, lists and ends the login sessions of admins.
/// </summary>
public class SessionService(
  IOpenIddictTokenManager tokenManager,
  IOpenIddictAuthorizationManager authorizationManager,
  IOpenIddictApplicationManager applicationManager,
  IIdentityRepository identityRepository)
{
  /// <summary>
  /// Name of the login parameter and session property with the description of the device and app.
  /// </summary>
  public const string DeviceInfo = "device_info";
  private const int MaxDeviceInfoLength = 100;

  /// <summary>
  /// Revokes all tokens and sessions of one user
  /// </summary>
  /// <param name="userId">Id of user</param>
  /// <param name="keptSessionId">Id of a session, which is not ended, or null to end all.</param>
  public async Task RevokeTokens(long userId, string? keptSessionId = null)
  {
    await foreach (var token in tokenManager.FindBySubjectAsync(userId.ToString()).ConfigureAwait(false))
    {
      if (keptSessionId == null || await tokenManager.GetAuthorizationIdAsync(token).ConfigureAwait(false) != keptSessionId)
      {
        await tokenManager.TryRevokeAsync(token).ConfigureAwait(false);
      }
    }

    await foreach (var authorization in authorizationManager.FindBySubjectAsync(userId.ToString()).ConfigureAwait(false))
    {
      if (keptSessionId == null || await authorizationManager.GetIdAsync(authorization).ConfigureAwait(false) != keptSessionId)
      {
        await authorizationManager.TryRevokeAsync(authorization).ConfigureAwait(false);
      }
    }

    await identityRepository.ReportPermissionsChanged(userId).ConfigureAwait(false);
  }

  /// <summary>
  /// Determines if a session of an admin was not ended.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <param name="sessionId">Id of the session.</param>
  /// <returns>True, if the session belongs to the admin and is valid.</returns>
  public async Task<bool> IsActive(long userId, string sessionId)
  {
    var authorization = await authorizationManager.FindByIdAsync(sessionId).ConfigureAwait(false);
    return authorization != null
      && await authorizationManager.GetSubjectAsync(authorization).ConfigureAwait(false) == userId.ToString()
      && await authorizationManager.HasStatusAsync(authorization, Statuses.Valid).ConfigureAwait(false);
  }

  /// <summary>
  /// Creates a new login session for the given principal of the client application with the given client id.
  /// </summary>
  /// <param name="principal">The principal the tokens of the session are issued for</param>
  /// <param name="clientId">Client id of the application the user logs in with</param>
  /// <param name="deviceInfo">Description of the device and app the user logs in with</param>
  /// <returns>Id of the created session or null, if the client application does not exist.</returns>
  public async Task<string?> CreateSession(ClaimsPrincipal principal, string? clientId, string? deviceInfo)
  {
    if (string.IsNullOrEmpty(clientId))
    {
      return null;
    }

    var application = await applicationManager.FindByClientIdAsync(clientId).ConfigureAwait(false);
    if (application == null)
    {
      return null;
    }

    var descriptor = new OpenIddictAuthorizationDescriptor
    {
      ApplicationId = await applicationManager.GetIdAsync(application).ConfigureAwait(false),
      CreationDate = DateTimeOffset.UtcNow,
      Principal = principal,
      Status = Statuses.Valid,
      Subject = principal.GetClaim(Claims.Subject),
      Type = AuthorizationTypes.AdHoc,
    };
    descriptor.Scopes.UnionWith(principal.GetScopes());

    deviceInfo = deviceInfo?.Trim();
    if (!string.IsNullOrEmpty(deviceInfo))
    {
      descriptor.Properties[DeviceInfo] = JsonSerializer.SerializeToElement(deviceInfo[..Math.Min(deviceInfo.Length, MaxDeviceInfoLength)]);
    }

    var authorization = await authorizationManager.CreateAsync(descriptor).ConfigureAwait(false);
    return await authorizationManager.GetIdAsync(authorization).ConfigureAwait(false);
  }

  /// <summary>
  /// Lists the active login sessions of one user.
  /// </summary>
  /// <param name="userId">Id of the user</param>
  /// <param name="currentSessionId">Id of the session of the current request</param>
  /// <returns>The active sessions, the most recently used first.</returns>
  public async Task<IList<Session>> ListSessions(long userId, string? currentSessionId)
  {
    var sessions = new List<Session>();
    var now = DateTimeOffset.UtcNow;
    await foreach (var authorization in authorizationManager.FindBySubjectAsync(userId.ToString()).ConfigureAwait(false))
    {
      if (!await authorizationManager.HasStatusAsync(authorization, Statuses.Valid).ConfigureAwait(false))
      {
        continue;
      }

      var id = await authorizationManager.GetIdAsync(authorization).ConfigureAwait(false);
      if (string.IsNullOrEmpty(id))
      {
        continue;
      }

      DateTimeOffset? lastActivity = null;
      var isActive = false;
      await foreach (var token in tokenManager.FindByAuthorizationIdAsync(id).ConfigureAwait(false))
      {
        var creationDate = await tokenManager.GetCreationDateAsync(token).ConfigureAwait(false);
        if (lastActivity == null || creationDate > lastActivity)
        {
          lastActivity = creationDate;
        }

        isActive |= await tokenManager.HasStatusAsync(token, Statuses.Valid).ConfigureAwait(false)
          && await tokenManager.GetExpirationDateAsync(token).ConfigureAwait(false) > now;
      }

      if (!isActive)
      {
        continue;
      }

      var properties = await authorizationManager.GetPropertiesAsync(authorization).ConfigureAwait(false);
      var deviceInfo = properties.TryGetValue(DeviceInfo, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
      var createdAt = await authorizationManager.GetCreationDateAsync(authorization).ConfigureAwait(false);
      sessions.Add(new Session(id, deviceInfo, createdAt, lastActivity, id == currentSessionId));
    }

    return [.. sessions.OrderByDescending(session => session.LastActivity)];
  }

  /// <summary>
  /// Ends one login session of a user by revoking the session and all of its tokens.
  /// </summary>
  /// <param name="userId">Id of the user the session belongs to</param>
  /// <param name="sessionId">Id of the session to be ended</param>
  /// <returns>False, if no session with the given id exists for the user.</returns>
  public async Task<bool> RevokeSession(long userId, string sessionId)
  {
    var authorization = await authorizationManager.FindByIdAsync(sessionId).ConfigureAwait(false);
    if (authorization == null || await authorizationManager.GetSubjectAsync(authorization).ConfigureAwait(false) != userId.ToString())
    {
      return false;
    }

    await authorizationManager.TryRevokeAsync(authorization).ConfigureAwait(false);
    await identityRepository.ReportPermissionsChanged(userId).ConfigureAwait(false);
    return true;
  }
}
