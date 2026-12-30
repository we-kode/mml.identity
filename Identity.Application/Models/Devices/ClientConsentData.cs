using System;

namespace Identity.Application.Models.Devices;

/// <summary>
/// An answer of a client to the privacy consent.
/// </summary>
/// <param name="Version">Version of the consent text the client answered.</param>
/// <param name="OnlineStatus">Whether the client shares its online status.</param>
/// <param name="FavoriteBackup">Whether the client stores its favorites on the server.</param>
/// <param name="SettingsBackup">Whether the client stores its settings on the server.</param>
/// <param name="Statistics">Whether the client reports its plays to the anonymous statistics.</param>
/// <param name="AnsweredAt">UTC time the user answered on the device.</param>
/// <param name="RecordedAt">UTC time the server received the answer.</param>
public record ClientConsentData(int Version, bool OnlineStatus, bool FavoriteBackup, bool SettingsBackup, bool Statistics, DateTime AnsweredAt, DateTime RecordedAt);
