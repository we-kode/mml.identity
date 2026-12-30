using Identity.Application.Models.ClientGroups;
using System;
using System.Collections.Generic;

namespace Identity.Application.Models.Devices
{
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
  }
}
