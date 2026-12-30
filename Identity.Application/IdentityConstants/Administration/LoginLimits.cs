using System;

namespace Identity.Application.IdentityConstants.Administration;

/// <summary>
/// Limits of failed logins of admins.
/// </summary>
public static class LoginLimits
{
  /// <summary>
  /// Failed logins of a name from one address, after which each further one has to wait.
  /// </summary>
  public const int FreeAttempts = 5;

  /// <summary>
  /// Failed logins from one address with any names, after which it has to wait for <see cref="MaxWait"/>.
  /// </summary>
  public const int MaxAttemptsPerAddress = 50;

  /// <summary>
  /// The time to wait after the free attempts. It doubles with each further failed login.
  /// </summary>
  public static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(5);

  /// <summary>
  /// The longest time to wait.
  /// </summary>
  public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(15);
}
