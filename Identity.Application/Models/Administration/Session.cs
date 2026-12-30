using System;

namespace Identity.Application.Models.Administration
{
  /// <summary>
  /// Represents one active login session of a user on one device.
  /// </summary>
  /// <param name="id">Id of the session</param>
  /// <param name="deviceInfo">Description of the device and app the session was created with or null, if unknown</param>
  /// <param name="createdAt">Date the session was created</param>
  /// <param name="lastActivity">Date the session was last used to issue tokens</param>
  /// <param name="isCurrent">Determines if this is the session of the current request</param>
  public class Session(string id, string? deviceInfo, DateTimeOffset? createdAt, DateTimeOffset? lastActivity, bool isCurrent)
  {
    /// <summary>
    /// Id of the session
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// Description of the device and app the session was created with or null, if unknown
    /// </summary>
    public string? DeviceInfo { get; } = deviceInfo;

    /// <summary>
    /// Date the session was created
    /// </summary>
    public DateTimeOffset? CreatedAt { get; } = createdAt;

    /// <summary>
    /// Date the session was last used to issue tokens
    /// </summary>
    public DateTimeOffset? LastActivity { get; } = lastActivity;

    /// <summary>
    /// Determines if this is the session of the current request
    /// </summary>
    public bool IsCurrent { get; } = isCurrent;
  }
}
