using Identity.Application.Models.Devices;
using System;

namespace Identity.Application.Contracts.Devices;

/// <summary>
/// Calculates the statistics of the registered clients.
/// </summary>
public interface IClientStatisticsRepository
{
  /// <summary>
  /// Loads the statistics of the registered clients.
  /// </summary>
  /// <param name="from">First UTC day of the range.</param>
  /// <param name="to">Last UTC day of the range.</param>
  /// <param name="now">The current time.</param>
  ClientStatistics GetStatistics(DateOnly from, DateOnly to, DateTime now);
}
