namespace Identity.Application.IdentityConstants.Devices;

/// <summary>
/// Limits of the code, with which admins confirm a new device.
/// </summary>
public static class ConfirmationLimits
{
  /// <summary>
  /// Number of digits of the code.
  /// </summary>
  public const int CodeLength = 4;

  /// <summary>
  /// Number of wrong codes, after which the device is deleted.
  /// </summary>
  public const int MaxWrongCodes = 5;
}
