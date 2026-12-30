using System;
using System.Collections.Generic;

namespace Identity.Application.Models.Devices;

/// <summary>
/// Statistics of the registered clients.
/// </summary>
/// <param name="Total">Number of registered clients.</param>
/// <param name="Active">Number of clients, which used the app within <paramref name="ActiveDays"/> days.</param>
/// <param name="ActiveDays">Number of days, within a client has to use the app to be active.</param>
/// <param name="CountedSince">First day, on which deletions and activities were counted, or null if none were counted yet.</param>
/// <param name="Days">Numbers of the clients per day of the requested range.</param>
/// <param name="Ios">Number of registered clients on iOS or iPadOS.</param>
/// <param name="Android">Number of registered clients on Android.</param>
/// <param name="SharingStatistics">Number of registered clients, which report their plays: all but those, whose latest consent refuses it. Clients without an answer use an app version, which does not ask.</param>
public record ClientStatistics(int Total, int Active, int ActiveDays, DateOnly? CountedSince, IList<ClientStatisticsDay> Days, int Ios = 0, int Android = 0, int SharingStatistics = 0);
