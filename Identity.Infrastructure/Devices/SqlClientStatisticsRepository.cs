using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Devices;
using Identity.Application.Types.Devices;
using Identity.DBContext;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Identity.Infrastructure.Devices;

public class SqlClientStatisticsRepository(Func<ApplicationDBContext> contextFactory) : IClientStatisticsRepository
{
  private static readonly string[] IosDevices = ["iPhone", "iPad", "iPod"];

  public ClientStatistics GetStatistics(DateOnly from, DateOnly to, DateTime now)
  {
    using var context = contextFactory();
    var devices = context.Applications
      .Where(app => !string.IsNullOrEmpty(app.Permissions))
      .Where(app => !string.IsNullOrWhiteSpace(app.DeviceIdentifier));
    var total = devices.Count();
    var activeSince = now.AddDays(-ClientStatisticsLimits.ActiveDays);
    var active = devices.Count(app => app.LastTokenRefreshDate >= activeSince);
    // iOS reports the model as e.g. "iPhone14,2", Android as the model name.
    var ios = devices
      .Select(app => app.DeviceIdentifier)
      .AsEnumerable()
      .Count(device => IosDevices.Any(prefix => device.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
    var sharing = devices.Count(app => context.ClientConsents
      .Where(c => c.ApplicationId == app.Id)
      .OrderByDescending(c => c.Id)
      .Select(c => (bool?)c.Statistics)
      .FirstOrDefault() != false);
    var countedSince = new[] { ClientActivityKind.DeletedByAdmin, ClientActivityKind.DeletedByClient, ClientActivityKind.Active }
      .Select(kind => context.ClientActivities.Where(a => a.Kind == (int)kind).Min(a => (DateOnly?)a.Day))
      .Min();
    var counts = context.ClientActivities
      .Where(a => a.Day >= from)
      .GroupBy(a => new { a.Day, a.Kind })
      .Select(g => new { g.Key.Day, g.Key.Kind, Count = g.Count() })
      .ToList();

    int Count(DateOnly day, ClientActivityKind kind) => counts.FirstOrDefault(c => c.Day == day && c.Kind == (int)kind)?.Count ?? 0;
    int Change(DateOnly day) => Count(day, ClientActivityKind.Registered) - Count(day, ClientActivityKind.DeletedByAdmin) - Count(day, ClientActivityKind.DeletedByClient);

    var endTotal = total - counts.Where(c => c.Day > to).Sum(c => c.Kind switch
    {
      (int)ClientActivityKind.Registered => c.Count,
      (int)ClientActivityKind.DeletedByAdmin or (int)ClientActivityKind.DeletedByClient => -c.Count,
      _ => 0,
    });
    var days = new List<ClientStatisticsDay>();
    for (var day = to; day >= from; day = day.AddDays(-1))
    {
      days.Add(new ClientStatisticsDay(
        day,
        endTotal,
        Count(day, ClientActivityKind.Registered),
        Count(day, ClientActivityKind.DeletedByAdmin),
        Count(day, ClientActivityKind.DeletedByClient),
        Count(day, ClientActivityKind.Active)));
      endTotal -= Change(day);
    }

    days.Reverse();
    return new ClientStatistics(total, active, ClientStatisticsLimits.ActiveDays, countedSince, days, ios, total - ios, sharing);
  }
}
