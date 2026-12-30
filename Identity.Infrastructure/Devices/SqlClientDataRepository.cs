using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Devices;
using Identity.DBContext;
using Identity.DBContext.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Infrastructure.Devices;

public class SqlClientDataRepository(Func<ApplicationDBContext> contextFactory) : IClientDataRepository
{
  public ClientData? GetClientData(string clientId)
  {
    using var context = contextFactory();
    var client = context.Applications
      .Include(app => app.Groups)
      .FirstOrDefault(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == clientId);
    if (client == null)
    {
      return null;
    }

    return new ClientData(
      client.ClientId!,
      client.DisplayName ?? "",
      client.DeviceIdentifier,
      client.RegistrationDate,
      client.LastTokenRefreshDate,
      [.. client.Groups.Select(g => g.Name).Order()],
      [.. context.ClientConsents
        .Where(c => c.ApplicationId == client.Id)
        .OrderByDescending(c => c.Id)
        .Select(c => new ClientConsentData(c.Version, c.OnlineStatus, c.FavoriteBackup, c.SettingsBackup, c.Statistics, c.AnsweredAt, c.RecordedAt))]);
  }

  public async Task<bool> SaveConsent(string clientId, ClientConsentData consent)
  {
    using var context = contextFactory();
    var applicationId = await context.Applications
      .Where(app => app.ClientId == clientId)
      .Select(app => app.Id)
      .FirstOrDefaultAsync()
      .ConfigureAwait(false);
    if (applicationId == null)
    {
      return false;
    }

    var stored = await context.ClientConsents
      .Where(c => c.ApplicationId == applicationId)
      .OrderByDescending(c => c.Id)
      .ToListAsync()
      .ConfigureAwait(false);
    var latest = stored.FirstOrDefault();
    if (latest != null
      && latest.Version == consent.Version
      && latest.OnlineStatus == consent.OnlineStatus
      && latest.FavoriteBackup == consent.FavoriteBackup
      && latest.SettingsBackup == consent.SettingsBackup
      && latest.Statistics == consent.Statistics)
    {
      return true;
    }

    context.ClientConsents.RemoveRange(stored.Skip(ConsentLimits.MaxEntries - 1));
    context.ClientConsents.Add(new ClientConsent
    {
      ApplicationId = applicationId,
      Version = consent.Version,
      OnlineStatus = consent.OnlineStatus,
      FavoriteBackup = consent.FavoriteBackup,
      SettingsBackup = consent.SettingsBackup,
      Statistics = consent.Statistics,
      AnsweredAt = consent.AnsweredAt,
      RecordedAt = consent.RecordedAt,
    });
    await context.SaveChangesAsync().ConfigureAwait(false);
    return true;
  }
}
