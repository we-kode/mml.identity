namespace Identity.Contracts.Devices;

/// <summary>
/// Request to confirm the code of a waiting device.
/// </summary>
public class ConfirmClientRequest
{
  /// <summary>
  /// The code shown on the device. Not needed, if the admin only compares it.
  /// </summary>
  public string? Code { get; set; }

  /// <summary>
  /// Whether the admin confirms a device, whose app is not able to show the code.
  /// </summary>
  public bool WithoutCode { get; set; }
}
