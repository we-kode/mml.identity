using Identity.Application.Models.ClientGroups;
using Identity.Application.Types.Devices;
using System;
using System.Collections.Generic;

namespace Identity.Application.Models.Devices;

/// <summary>
/// Represents a client in the application
/// </summary>
/// <remarks>
/// Inits a client
/// </remarks>
/// <param name="clientId">The id of the client</param>
/// <param name="displayName">The display name of the client</param>
/// <param name="lastTokenRefreshDate">The last date and time the client requested a new token</param>
/// <param name="deviceIdentifier">An identification of the device the client belongs to, to differentiate between devices. E.g. the device name.</param>
/// <param name="groups">List of groups the client is assigned to.</param>
public class Client(
  string clientId,
  string displayName,
  string deviceIdentifier,
  ICollection<Group> groups
  )
{
  /// <summary>
  /// The id of the client
  /// </summary>
  public string ClientId { get; } = clientId;

  /// <summary>
  /// The display name of the client
  /// </summary>
  public string DisplayName { get; } = displayName;

  /// <summary>
  /// An identification of the device the client belongs to, to differentiate between devices. E.g. the device name.
  /// </summary>
  public string DeviceIdentifier { get; } = deviceIdentifier;

  /// <summary>
  /// The last date and time the client requested a new token.
  /// </summary>
  public DateTime LastTokenRefreshDate { get; set; }

  /// <summary>
  /// List of groups the client is assigned to.
  /// </summary>
  public ICollection<Group> Groups { get; set; } = groups ?? [];

  /// <summary>
  /// Whether the client sent a heartbeat recently.
  /// </summary>
  public bool IsOnline { get; set; }

  /// <summary>
  /// Whether the online client is playing something.
  /// </summary>
  public bool IsListening { get; set; }

  /// <summary>
  /// Whether an admin approved the client. Until then it receives no data.
  /// </summary>
  public bool IsApproved { get; set; } = true;

  /// <summary>
  /// How the code of the device has to be confirmed before the approval.
  /// </summary>
  public ClientConfirmation Confirmation { get; set; }

  /// <summary>
  /// The code to compare with the one of the device or null, if it is not compared.
  /// </summary>
  public string? ConfirmationCode { get; set; }

  /// <summary>
  /// Whether the app of the device is able to show the code.
  /// </summary>
  public bool ShowsCode { get; set; }
}
