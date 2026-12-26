using System;

namespace Identity.DBContext.Models
{
  /// <summary>
  /// An answer of a client to the privacy consent, deleted together with the client. A changed answer is stored as new entry.
  /// </summary>
  public class ClientConsent
  {
    /// <summary>
    /// Id of the entry.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Id of the application of the client.
    /// </summary>
    public string ApplicationId { get; set; } = null!;

    /// <summary>
    /// The application of the client.
    /// </summary>
    public OpenIddictClientApplication Application { get; set; } = null!;

    /// <summary>
    /// Version of the consent text the client answered.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Whether the client shares its online status.
    /// </summary>
    public bool OnlineStatus { get; set; }

    /// <summary>
    /// Whether the client stores its favorites on the server.
    /// </summary>
    public bool FavoriteBackup { get; set; }

    /// <summary>
    /// Whether the client stores its settings on the server.
    /// </summary>
    public bool SettingsBackup { get; set; }

    /// <summary>
    /// Whether the client reports its plays to the anonymous statistics.
    /// </summary>
    public bool Statistics { get; set; }

    /// <summary>
    /// UTC time the user answered on the device.
    /// </summary>
    public DateTime AnsweredAt { get; set; }

    /// <summary>
    /// UTC time the server received the answer.
    /// </summary>
    public DateTime RecordedAt { get; set; }
  }
}
