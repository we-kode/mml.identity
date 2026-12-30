using System.Text.Json.Serialization;

namespace Identity.Application.Types.Devices;

/// <summary>
/// How an admin confirms, that a device to be approved is the expected one.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClientConfirmation>))]
public enum ClientConfirmation
{
  /// <summary>
  /// No code is used or the code is confirmed already.
  /// </summary>
  [JsonStringEnumMemberName("off")]
  Off = 0,

  /// <summary>
  /// The admin compares the code of the device with the own one.
  /// </summary>
  [JsonStringEnumMemberName("compare")]
  Compare = 1,

  /// <summary>
  /// The admin enters the code of the device.
  /// </summary>
  [JsonStringEnumMemberName("enter")]
  Enter = 2,
}
