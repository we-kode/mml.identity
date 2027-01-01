using Identity.Application.Models.Devices;
using System;
using System.ComponentModel.DataAnnotations;

namespace Identity.Contracts.Devices;

/// <summary>
/// Answer of a client to the privacy consent.
/// </summary>
public class ConsentRequest
{
  /// <summary>
  /// Version of the consent text the client answered.
  /// </summary>
  [Range(1, int.MaxValue)]
  public int Version { get; set; }

  /// <summary>
  /// Whether the client shares its online status.
  /// </summary>
  [Required]
  public bool? OnlineStatus { get; set; }

  /// <summary>
  /// Whether the client stores its favorites on the server.
  /// </summary>
  [Required]
  public bool? FavoriteBackup { get; set; }

  /// <summary>
  /// Whether the client stores its settings on the server.
  /// </summary>
  [Required]
  public bool? SettingsBackup { get; set; }

  /// <summary>
  /// Whether the client reports its plays to the anonymous statistics.
  /// </summary>
  [Required]
  public bool? Statistics { get; set; }

  /// <summary>
  /// Time the user answered on the device.
  /// </summary>
  [Required]
  public DateTimeOffset? AnsweredAt { get; set; }

  /// <summary>
  /// Creates the answer to be stored. An answer of the future is stored with the current time.
  /// </summary>
  /// <param name="nowUtc">The current time in UTC.</param>
  /// <returns>The answer of the client.</returns>
  public ClientConsentData ToConsent(DateTime nowUtc)
  {
    var answeredAt = AnsweredAt!.Value.UtcDateTime;
    return new ClientConsentData(
      Version,
      OnlineStatus!.Value,
      FavoriteBackup!.Value,
      SettingsBackup!.Value,
      Statistics!.Value,
      answeredAt < nowUtc ? answeredAt : nowUtc,
      nowUtc);
  }
}
