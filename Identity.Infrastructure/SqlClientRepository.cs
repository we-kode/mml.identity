using CryptoHelper;
using Identity.Application.Contracts;
using Identity.Application.Models;
using Identity.Application.Services;
using Identity.Application.Types;
using Identity.DBContext;
using Identity.DBContext.Models;
using Messages.Events;
using Microsoft.EntityFrameworkCore;

using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;
using ClientStatisticsLimits = Identity.Application.IdentityConstants.ClientStatisticsLimits;
using ConsentLimits = Identity.Application.IdentityConstants.ConsentLimits;
using DBGroup = Identity.DBContext.Models.Group;

namespace Identity.Infrastructure
{
  public class SqlClientRepository(
    Func<ApplicationDBContext> contextFactory,
    IGroupRepository groupRepository,
    OnlineClients onlineClients
    ) : IClientRepository
  {
    private static readonly string[] IosDevices = ["iPhone", "iPad", "iPod"];

    public Clients ListClients(TagFilter tagFilter, string? filter, int skip, int take)
    {
      using var context = contextFactory();
      var query = context.Applications
        .Include(app => app.Groups)
        .Where(app => !string.IsNullOrEmpty(app.Permissions))
        .Where(app => !string.IsNullOrWhiteSpace(app.DeviceIdentifier))
        .Where(app => string.IsNullOrEmpty(filter) || EF.Functions.ILike(app.DisplayName ?? "", $"%{filter}%"));

      if (tagFilter.Groups.Count > 0)
      {
        query = tagFilter.Inverted.Contains("groups", StringComparer.OrdinalIgnoreCase)
          ? query.Where(c => !c.Groups.Any(g => tagFilter.Groups.Contains(g.Id)))
          : query.Where(c => c.Groups.Any(g => tagFilter.Groups.Contains(g.Id)));
      }

      DateTime oldestDate = DateTime.UtcNow.Subtract(new TimeSpan(24, 0, 0));
      if (tagFilter.OnlyNew)
      {
        query = query.Where(c => c.RegistrationDate >= oldestDate);
      }

      if (tagFilter.Inactive)
      {
        query = query.Where(c => c.LastTokenRefreshDate < oldestDate.AddYears(-1));
      }

      var online = onlineClients.Online(DateTime.UtcNow);
      if (tagFilter.Online)
      {
        var onlineIds = online.Keys.ToList();
        query = query.Where(c => onlineIds.Contains(c.ClientId!));
      }

      var count = query.Count();
      var clients = query
        .OrderBy(app => app.DisplayName)
        .Select(app => MapModel(app))
        .Skip(skip)
        .Take(take)
        .ToList();
      foreach (var client in clients)
      {
        client.IsOnline = online.TryGetValue(client.ClientId, out var listening);
        client.IsListening = listening;
      }

      return new Clients
      {
        TotalCount = count,
        Items = clients
      };
    }

    public async Task DeleteClient(string id, bool byClient = false)
    {
      onlineClients.Remove(id);
      using var context = contextFactory();
      var client = context.Applications.FirstOrDefault(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == id);
      if (client == null)
      {
        return;
      }

      context.Tokens.RemoveRange(context.Tokens.Where(token => token.Application == client));
      context.Authorizations.RemoveRange(context.Authorizations.Where(authorization => authorization.Application == client));
      context.ClientConsents.RemoveRange(context.ClientConsents.Where(consent => consent.ApplicationId == client.Id));
      context.Applications.Remove(client);
      context.OutboxMessages.Add(OutboxMessage.Create(new ClientStateUpdated(id)));
      if (IsDevice(client))
      {
        AddActivity(context, byClient ? ClientActivityKind.DeletedByClient : ClientActivityKind.DeletedByAdmin, DateTime.UtcNow);
      }
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task Update(Client client)
    {
      try
      {
        await TryUpdate(client).ConfigureAwait(false);
      }
      catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
      {
        // a concurrent update assigned the same group meanwhile, so the groups are compared with the stored ones again
        await TryUpdate(client).ConfigureAwait(false);
      }
    }

    private async Task TryUpdate(Client client)
    {
      using var context = contextFactory();

      var clientToBeUpdated = context.Applications
        .Include(app => app.Groups)
        .First(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == client.ClientId);

      clientToBeUpdated.DisplayName = client.DisplayName;
      clientToBeUpdated.DeviceIdentifier = client.DeviceIdentifier;

      var addedGroups = client.Groups
        .Where(g => groupRepository.GroupExists(g.Id).GetAwaiter().GetResult())
        .Where(g => !clientToBeUpdated.Groups.Select(cg => cg.Id).Contains(g.Id))
        .Select(g => new DBGroup
        {
          Id = g.Id,
          Name = g.Name,
          IsDefault = g.IsDefault
        })
        .ToArray();

      var deletedGroups = clientToBeUpdated.Groups
        .Where(g => !client.Groups.Select(cg => cg.Id).Contains(g.Id))
        .ToArray();

      foreach (var addedGroup in addedGroups)
      {
        clientToBeUpdated.Groups.Add(addedGroup);
      }

      foreach (var deletedGroup in deletedGroups)
      {
        clientToBeUpdated.Groups.Remove(deletedGroup);
      }

      context.OutboxMessages.Add(OutboxMessage.Create(new ClientStateUpdated(client.ClientId)));
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public string? GetPublicKey(string clientId)
    {
      using var context = contextFactory();
      return context.Applications.FirstOrDefault(app => app.ClientId == clientId)?.PublicKey;
    }

    public async Task CreateClient(string clientId, string clientSecret, string b64PublicKey, string displayName, string deviceIdentifier)
    {
      using var context = contextFactory();

      var defaultGroups = context.Groups
        .Where(g => g.IsDefault)
        .ToArray();

      var client = new OpenIddictClientApplication
      {
        ClientId = clientId,
        ClientSecret = PasswordHasher.HashPassword(clientSecret),
        PublicKey = b64PublicKey,
        Permissions = JsonSerializer.Serialize(new[]
        {
          Permissions.Endpoints.Token,
          Permissions.GrantTypes.ClientCredentials
        }),
        ClientType = ClientTypes.Confidential,
        DisplayName = displayName,
        DeviceIdentifier = deviceIdentifier,
        Groups = defaultGroups,
        RegistrationDate = DateTime.UtcNow,
      };

      context.Applications.Add(client);
      AddActivity(context, ClientActivityKind.Registered, client.RegistrationDate);
      context.OutboxMessages.Add(OutboxMessage.Create(new ClientStateUpdated(client.ClientId)));
      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public bool AdminAppExists()
    {
      using var context = contextFactory();
      return context.Applications.Any(app => !string.IsNullOrEmpty(app.Permissions) && EF.Functions.Like(app.Permissions ?? "", $"%{GrantTypes.Password}%"));
    }

    public async Task<Guid> CreateAdminApp()
    {
      using var context = contextFactory();
      var clientId = Guid.NewGuid();
      var client = new OpenIddictClientApplication
      {
        ClientId = clientId.ToString(),
        DisplayName = "Admin App",
        Permissions = JsonSerializer.Serialize(new[]
        {
          Permissions.Endpoints.Token,
          Permissions.Endpoints.EndSession,
          Permissions.GrantTypes.Password,
          Permissions.GrantTypes.RefreshToken,
          Scopes.OfflineAccess
        }),
        ClientType = ClientTypes.Public
      };
      context.Applications.Add(client);
      await context.SaveChangesAsync().ConfigureAwait(false);
      return clientId;
    }

    public IList<Guid> ListAdminClientIds()
    {
      using var context = contextFactory();
      return [.. context.Applications
        .Where(app => EF.Functions.ILike(app.Permissions ?? "", $"%{Permissions.GrantTypes.Password}%"))
        .Select(app => Guid.Parse(app.ClientId!))];
    }

    public bool ClientExists(string clientId)
    {
      using var context = contextFactory();
      return context.Applications.Any(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == clientId);
    }

    public Client GetClient(string id)
    {
      using var context = contextFactory();
      var client = context.Applications
        .Include(app => app.Groups)
        .First(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == id);
      return MapModel(client);
    }

    public void UpdateTokenRequestDate(string clientId)
    {
      using var context = contextFactory();
      var client = context.Applications.FirstOrDefault(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == clientId);
      if (client == null)
      {
        return;
      }
      var now = DateTime.UtcNow;
      if (IsDevice(client) && client.LastTokenRefreshDate.Date < now.Date)
      {
        AddActivity(context, ClientActivityKind.Active, now);
      }

      client.LastTokenRefreshDate = now;
      context.SaveChanges();
    }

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

    private static bool IsDevice(OpenIddictClientApplication client) => !string.IsNullOrWhiteSpace(client.DeviceIdentifier);

    private static void AddActivity(ApplicationDBContext context, ClientActivityKind kind, DateTime time)
    {
      context.ClientActivities.Add(new ClientActivity { Day = DateOnly.FromDateTime(time), Kind = (int)kind });
    }

    private static Client MapModel(OpenIddictClientApplication client)
    {
      return new Client(
        client.ClientId ?? "",
        client.DisplayName ?? "",
        client.DeviceIdentifier,
        [.. client.Groups.Select(g => new Application.Models.Group(
          g.Id, g.Name, g.IsDefault
        ))])
      {
        LastTokenRefreshDate = client.LastTokenRefreshDate
      };
    }

    public bool IsApiClient(string clientId, string clientSecret)
    {
      using var context = contextFactory();
      var client = context.Applications.FirstOrDefault(app => app.ClientType == ClientTypes.Confidential && string.IsNullOrWhiteSpace(app.DeviceIdentifier) &&
        !string.IsNullOrEmpty(app.ClientId) && app.ClientId == clientId
      );
      return client != null && PasswordHasher.VerifyHashedPassword(client.ClientSecret, clientSecret);
    }

    public IList<string> GetApiClients()
    {
      using var context = contextFactory();
      var clients = context.Applications
        .Where(app => app.ClientType == ClientTypes.Confidential && string.IsNullOrWhiteSpace(app.DeviceIdentifier))
        .Select(app => app.ClientId)
        .ToList();

      return clients!;
    }

    public void Assign(List<string> clients, List<Guid> initGroups, List<Guid> groups)
    {
      using var context = contextFactory();
      var cAssing = context.Applications
        .Include(app => app.Groups)
        .Where(app => !string.IsNullOrEmpty(app.ClientId) && clients.Contains(app.ClientId)).ToList();
      var gAssign = context.Groups
       .Where(g => groups.Contains(g.Id));
      foreach (var client in cAssing)
      {
        client.Groups = [.. client.Groups.Where(cg => initGroups.Contains(cg.Id) && !groups.Contains(cg.Id)).Union(gAssign)];
      }
      context.SaveChanges();
    }

    public Groups GetAssignedGroups(List<string> clients)
    {
      using var context = contextFactory();
      var groups = context.Groups
        .Where(g => g.Clients.Any(c => !string.IsNullOrEmpty(c.ClientId) && clients.Contains(c.ClientId)));

      var count = groups.Count();

      return new Groups
      {
        TotalCount = count,
        Items = [.. groups.Select(g => new Application.Models.Group(g.Id, g.Name, g.IsDefault))],
      };
    }
  }
}
