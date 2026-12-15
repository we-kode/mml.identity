using System;
using System.Collections.Generic;

namespace Identity.Application.IdentityConstants;

/// <summary>
/// Names and limits of the rate limit policies.
/// </summary>
public static class RateLimits
{
  /// <summary>
  /// Limits how often a client requests the data stored about it.
  /// </summary>
  public const string ClientData = "ClientData";

  /// <summary>
  /// Permits and window of each policy.
  /// </summary>
  public static readonly IReadOnlyDictionary<string, (int Permits, TimeSpan Window)> Policies = new Dictionary<string, (int, TimeSpan)>
  {
    [ClientData] = (3, TimeSpan.FromMinutes(10)),
  };
}
