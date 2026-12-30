using Identity.Application.IdentityConstants.Administration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Identity.Application.Services.Administration;

/// <summary>
/// Slows down guessing the passwords of admins. Accounts are never locked, so nobody can lock out an admin from another address.
/// </summary>
public class LoginThrottle(TimeProvider time)
{
  private static readonly TimeSpan Forgotten = LoginLimits.MaxWait * 2;
  private const int MaxNameLength = 256;

  private readonly Lock sync = new();
  private readonly Dictionary<(string Address, string? Name), (int Count, DateTimeOffset LastAttempt, DateTimeOffset BlockedUntil)> attempts = [];
  private DateTimeOffset nextCleanup;

  /// <summary>
  /// Counts a login before its password is checked, so parallel logins are counted too.
  /// </summary>
  /// <param name="name">The name of the admin.</param>
  /// <param name="address">The address of the device.</param>
  /// <returns>The time to wait, if the login must not be tried now, otherwise null.</returns>
  public TimeSpan? Start(string? name, IPAddress? address)
  {
    var now = time.GetUtcNow();
    var (byName, byAddress) = Keys(name, address);
    lock (sync)
    {
      Cleanup(now);
      var blockedUntil = new[] { byName, byAddress }.Max(key => attempts.GetValueOrDefault(key).BlockedUntil);
      if (blockedUntil > now)
      {
        return blockedUntil - now;
      }

      Count(byName, now, count => count < LoginLimits.FreeAttempts ? TimeSpan.Zero : LoginLimits.FirstWait * Math.Pow(2, Math.Min(count - LoginLimits.FreeAttempts, 10)));
      Count(byAddress, now, count => count < LoginLimits.MaxAttemptsPerAddress ? TimeSpan.Zero : LoginLimits.MaxWait);
      return null;
    }
  }

  /// <summary>
  /// Forgets the failed logins of a name after a successful one.
  /// </summary>
  /// <param name="name">The name of the admin.</param>
  /// <param name="address">The address of the device.</param>
  public void Succeeded(string? name, IPAddress? address)
  {
    var (byName, byAddress) = Keys(name, address);
    lock (sync)
    {
      attempts.Remove(byName);
      if (attempts.TryGetValue(byAddress, out var counted))
      {
        attempts[byAddress] = (counted.Count - 1, counted.LastAttempt, default);
      }
    }
  }

  private void Count((string, string?) key, DateTimeOffset now, Func<int, TimeSpan> wait)
  {
    var count = attempts.GetValueOrDefault(key).Count + 1;
    var delay = wait(count);
    attempts[key] = (count, now, now + (delay < LoginLimits.MaxWait ? delay : LoginLimits.MaxWait));
  }

  private void Cleanup(DateTimeOffset now)
  {
    if (now < nextCleanup)
    {
      return;
    }

    nextCleanup = now + TimeSpan.FromMinutes(1);
    foreach (var key in attempts.Where(a => a.Value.LastAttempt + Forgotten < now).Select(a => a.Key).ToList())
    {
      attempts.Remove(key);
    }
  }

  private static ((string, string?) ByName, (string, string?) ByAddress) Keys(string? name, IPAddress? address)
  {
    var network = Network(address);
    var normalized = (name ?? string.Empty).Trim().ToUpperInvariant();
    return ((network, normalized[..Math.Min(normalized.Length, MaxNameLength)]), (network, null));
  }

  // One device can use every IPv6 address of its /64 network.
  private static string Network(IPAddress? address)
  {
    if (address == null || address.IsIPv4MappedToIPv6 || address.AddressFamily != AddressFamily.InterNetworkV6)
    {
      return address?.MapToIPv4().ToString() ?? string.Empty;
    }

    return Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8));
  }
}
