using Identity.Application.Types.Devices;

namespace Identity.Application.Models.Devices;

/// <summary>
/// Global settings of the registration of devices.
/// </summary>
public class RegistrationSettings
{
  /// <summary>
  /// How admins confirm the code of a new device.
  /// </summary>
  public ClientConfirmation Confirmation { get; set; }
}
