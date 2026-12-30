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

namespace Identity.Application.Services.Administration
{
  /// <summary>
  /// Handles identity functions.
  /// </summary>
  public class ApplicationService(
    IIdentityRepository identityRepository,
    IOpenIddictTokenManager tokenManager,
    IOpenIddictAuthorizationManager authorizationManager,
    IOpenIddictApplicationManager applicationManager)
  {
    /// <summary>
    /// Name of the login parameter and session property with the description of the device and app.
    /// </summary>
    public const string DeviceInfo = "device_info";
    private const int MaxDeviceInfoLength = 100;

    /// <summary>
    /// Creates a new user login
    /// </summary>
    /// <param name="userName">Name of the user</param>
    /// <param name="initPassword">The initial password for the created user</param>
    public async Task<User> Create(string userName, string initPassword)
    {
      if (await identityRepository.UserExists(userName).ConfigureAwait(false))
      {
        throw new ArgumentException($"User with name {nameof(userName)} already exists.");
      }
      var user = await identityRepository.CreateNewUser(userName, initPassword).ConfigureAwait(false);
      return user;
    }

    /// <summary>
    /// Deletes one user account
    /// </summary>
    /// <param name="actualUserId">The user id who performs the action</param>
    /// <param name="userId">Id of user to be deleted</param>
    /// <returns>False, if the user was kept, because it is the own account or the last superadmin.</returns>
    public async Task<bool> DeleteUser(long actualUserId, long userId)
    {
      if (actualUserId == userId)
      {
        return false;
      }

      if (!await identityRepository.Delete(userId).ConfigureAwait(false))
      {
        return false;
      }

      await RevokeTokens(userId).ConfigureAwait(false);
      return true;
    }

    /// <summary>
    /// Updates one user account
    /// </summary>
    /// <param name="id">User id</param>
    /// <param name="userName">User new name</param>
    /// <param name="changedPassword">New init password. Null if only name was changed.</param>
    /// <returns></returns>
    public async Task UpdateUser(long id, string userName, string? changedPassword)
    {
      await identityRepository.UpdateUserName(id, userName);
      if (!string.IsNullOrEmpty(changedPassword))
      {
        await identityRepository.ResetPassword(id, changedPassword).ConfigureAwait(false);
        await RevokeTokens(id).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Revokes all tokens and sessions of one user
    /// </summary>
    /// <param name="userId">Id of uiser</param>
    public async Task RevokeTokens(long userId)
    {
      await foreach (var token in tokenManager.FindBySubjectAsync(userId.ToString()).ConfigureAwait(false))
      {
        await tokenManager.TryRevokeAsync(token).ConfigureAwait(false);
      }

      await foreach (var authorization in authorizationManager.FindBySubjectAsync(userId.ToString()).ConfigureAwait(false))
      {
        await authorizationManager.TryRevokeAsync(authorization).ConfigureAwait(false);
      }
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
      return true;
    }

    /// <summary>
    /// Updates one user account
    /// </summary>
    /// <param name="id">User id</param>
    /// <param name="userName">User new email</param>
    /// <param name="oldPassword">The oldPassword of the user or null, if password was not changed.</param>
    /// <param name="newPassword">The new password of user or null if password was not changed.</param>
    /// <returns>True, if update was successful</returns>
    public async Task<bool> Update(long id, string userName, string? oldPassword = "", string? newPassword = "")
    {
      await identityRepository.UpdateUserName(id, userName).ConfigureAwait(false);
      if (string.IsNullOrEmpty(oldPassword) || string.IsNullOrEmpty(newPassword))
      {
        return true;
      }

      return await identityRepository.UpdateUserPassword(id, oldPassword, newPassword).ConfigureAwait(false);
    }
  }
}
