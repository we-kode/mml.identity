using Identity.Extensions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PasswordGenerator;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Identity.Sockets;

/// <summary>
/// Creates the tokens, with which clients register at the admin of a connection, and renews them while the connection exists.
/// </summary>
public class RegistrationTokens(IConfiguration configuration, IDistributedCache cache, IHubContext<RegisterClientHub> hubContext, ILogger<RegistrationTokens> logger)
{
  private const string REGISTRATION_TOKEN_INTERVAL = "Registration:REGISTRATION_TOKEN_INTERVAL_MIN";
  private const string TOKEN_LENGTH = "Registration:TOKEN_LENGTH";
  private const string APP_KEY = "APP_KEY";
  private const string TokenKey = "registration-token:";

  // Of several registrations with the same token only one may read it.
  private static readonly SemaphoreSlim redeeming = new(1);

  private TimeSpan Interval => TimeSpan.FromMinutes(int.Parse(configuration[REGISTRATION_TOKEN_INTERVAL] ?? "1"));

  /// <summary>
  /// Sends a token to the connection and renews it until <see cref="Remove"/> is called for the connection.
  /// </summary>
  /// <param name="connectionId">The id of the connection of the admin.</param>
  public async Task Run(string connectionId)
  {
    var isNew = await TryRenew(connectionId, true).ConfigureAwait(false) == null;
    using var timer = new PeriodicTimer(Interval);
    while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
    {
      if (await TryRenew(connectionId, isNew).ConfigureAwait(false) is not { } renewed)
      {
        continue;
      }

      if (!renewed)
      {
        return;
      }

      isNew = false;
    }
  }

  /// <summary>
  /// Replaces the token of the connection and sends the new one.
  /// </summary>
  /// <param name="connectionId">The id of the connection of the admin.</param>
  /// <param name="isNew">True, if the connection has no token yet.</param>
  /// <returns>False, if the connection does not exist anymore, so no token was created.</returns>
  public async Task<bool> Renew(string connectionId, bool isNew)
  {
    // because cache is just only a key value store we need to add both token and connection as key,
    // so the validation of token and validation of existing connection can be proceeded.
    // token validation needs to map to one connectionId to inform the admin by this connection for a successful client registration
    var oldToken = await cache.GetStringAsync(connectionId).ConfigureAwait(false);
    if (!isNew && string.IsNullOrEmpty(oldToken))
    {
      return false;
    }

    if (!string.IsNullOrEmpty(oldToken))
    {
      await cache.RemoveAsync(TokenKey + oldToken).ConfigureAwait(false);
    }

    var token = new Password(int.Parse(configuration[TOKEN_LENGTH] ?? "12")).IncludeLowercase().IncludeUppercase().IncludeNumeric().IncludeSpecial("-_").Next();
    // The token expires on its own, if it is not renewed or removed, e.g. after a crash. The connection has to outlive it to be renewed.
    await cache.SetStringAsync(connectionId, token, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Interval * 3 }).ConfigureAwait(false);
    await cache.SetStringAsync(TokenKey + token, connectionId, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Interval }).ConfigureAwait(false);
    await hubContext.Clients.Group(connectionId)
      .SendAsync("REGISTER_TOKEN_UPDATED", new RegistrationInformation(token, configuration[APP_KEY] ?? string.Empty, configuration.GetServerName()))
      .ConfigureAwait(false);
    return true;
  }

  /// <summary>
  /// Uses a token for one registration and removes it.
  /// </summary>
  /// <param name="token">The token of the registration.</param>
  /// <returns>The id of the connection of the admin or null, if the token is not valid.</returns>
  public async Task<string?> Redeem(string token)
  {
    await redeeming.WaitAsync().ConfigureAwait(false);
    try
    {
      var connectionId = await cache.GetStringAsync(TokenKey + token).ConfigureAwait(false);
      if (!string.IsNullOrEmpty(connectionId))
      {
        await cache.RemoveAsync(TokenKey + token).ConfigureAwait(false);
      }

      return connectionId;
    }
    finally
    {
      redeeming.Release();
    }
  }

  /// <summary>
  /// Removes the token of the connection.
  /// </summary>
  /// <param name="connectionId">The id of the connection of the admin.</param>
  public async Task Remove(string connectionId)
  {
    var token = await cache.GetStringAsync(connectionId).ConfigureAwait(false);
    if (!string.IsNullOrEmpty(token))
    {
      await cache.RemoveAsync(TokenKey + token).ConfigureAwait(false);
      await cache.RemoveAsync(connectionId).ConfigureAwait(false);
    }
  }

  /// <summary>
  /// Informs the admin of the connection about a successful registration.
  /// </summary>
  /// <param name="connectionId">The id of the connection of the admin.</param>
  /// <param name="clientId">Id of the registered client.</param>
  public Task NotifyRegistered(string connectionId, string clientId) =>
    hubContext.Clients.Group(connectionId).SendAsync("CLIENT_REGISTERED", clientId);

  // returns null, if the renewal failed, e.g. because the cache is not available, so it is tried again later
  private async Task<bool?> TryRenew(string connectionId, bool isNew)
  {
    try
    {
      return await Renew(connectionId, isNew).ConfigureAwait(false);
    }
    catch (Exception e)
    {
      logger.LogWarning("The registration token could not be renewed: {Error}", e.Message);
      return null;
    }
  }
}
