namespace Identity.Application.IdentityConstants
{
  /// <summary>
  /// Defines constants of the client statistics.
  /// </summary>
  public static class ClientStatisticsLimits
  {
    /// <summary>
    /// Largest number of days of a statistics range.
    /// </summary>
    public const int MaxDays = 3660;

    /// <summary>
    /// Number of days, within a client has to use the app to be active.
    /// </summary>
    public const int ActiveDays = 30;
  }
}
