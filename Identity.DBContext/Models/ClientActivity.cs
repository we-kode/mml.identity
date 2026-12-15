using System;

namespace Identity.DBContext.Models
{
  /// <summary>
  /// An anonymous activity of a client on a day, e.g. its registration. The client itself is not stored.
  /// </summary>
  public class ClientActivity
  {
    /// <summary>
    /// Sequential id of the activity.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// UTC day of the activity.
    /// </summary>
    public DateOnly Day { get; set; }

    /// <summary>
    /// Kind of the activity, see the ClientActivityKind of the application.
    /// </summary>
    public int Kind { get; set; }
  }
}
