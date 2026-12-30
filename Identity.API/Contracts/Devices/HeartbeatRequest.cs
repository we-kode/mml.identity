namespace Identity.Contracts.Devices;

/// <summary>
/// Heartbeat of a client, which shows that it is online.
/// </summary>
public class HeartbeatRequest
{
  /// <summary>
  /// Whether the client is currently playing something. What is played is not sent.
  /// </summary>
  public bool Listening { get; set; }
}
