using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Identity.Application.Services.Devices;

/// <summary>
/// Keeps in memory which clients are online and whether they are listening. Nothing is stored in the database.
/// </summary>
public class OnlineClients
{
  /// <summary>
  /// Time after the last heartbeat, after which a client is offline.
  /// </summary>
  public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

  private readonly ConcurrentDictionary<string, (DateTime LastSeen, bool Listening)> clients = new();

  /// <summary>
  /// Raised when a client comes online, goes offline or starts or stops listening, with the id of the client, whether it is online and whether it is listening.
  /// </summary>
  public event Action<string, bool, bool>? Changed;

  /// <summary>
  /// Marks the client as online.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="listening">Whether the client is listening.</param>
  /// <param name="nowUtc">The current time in UTC.</param>
  public void Seen(string clientId, bool listening, DateTime nowUtc)
  {
    var changed = !clients.TryGetValue(clientId, out var previous) || previous.Listening != listening;
    clients[clientId] = (nowUtc, listening);
    if (changed)
    {
      Changed?.Invoke(clientId, true, listening);
    }
  }

  /// <summary>
  /// Marks the client as offline.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  public void Remove(string clientId)
  {
    if (clients.TryRemove(clientId, out _))
    {
      Changed?.Invoke(clientId, false, false);
    }
  }

  /// <summary>
  /// Marks the clients without heartbeat within <see cref="Timeout"/> as offline.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  public void Expire(DateTime nowUtc)
  {
    foreach (var expired in clients.Where(c => nowUtc - c.Value.LastSeen > Timeout).ToList())
    {
      if (clients.TryRemove(expired))
      {
        Changed?.Invoke(expired.Key, false, false);
      }
    }
  }

  /// <summary>
  /// Returns the ids of the online clients and whether they are listening. Clients without heartbeat within <see cref="Timeout"/> are marked as offline.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  public IReadOnlyDictionary<string, bool> Online(DateTime nowUtc)
  {
    Expire(nowUtc);
    return clients.ToDictionary(c => c.Key, c => c.Value.Listening);
  }
}
