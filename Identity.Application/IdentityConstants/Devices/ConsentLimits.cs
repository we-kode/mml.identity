namespace Identity.Application.IdentityConstants.Devices;

/// <summary>
/// Limits of the stored answers to the privacy consent.
/// </summary>
public static class ConsentLimits
{
  /// <summary>
  /// Number of the latest answers kept per client. Older ones are deleted, when a changed answer is stored.
  /// </summary>
  public const int MaxEntries = 10;
}
