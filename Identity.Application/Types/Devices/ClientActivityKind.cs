namespace Identity.Application.Types.Devices;

/// <summary>
/// Kinds of the anonymous client activities, which are counted for the statistics.
/// </summary>
public enum ClientActivityKind
{
  /// <summary>
  /// A client was registered.
  /// </summary>
  Registered = 0,

  /// <summary>
  /// A client was deleted by an admin.
  /// </summary>
  DeletedByAdmin = 1,

  /// <summary>
  /// A client removed its registration itself.
  /// </summary>
  DeletedByClient = 2,

  /// <summary>
  /// A client used the app on a day. Counted once per client and day.
  /// </summary>
  Active = 3,
}
