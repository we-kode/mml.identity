using CryptoHelper;
using Identity.Application.Contracts.Devices;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Application.Types.Devices;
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

namespace Identity.Infrastructure.Devices;

public class SqlClientRepository(
  Func<ApplicationDBContext> contextFactory,
  OnlineClients onlineClients
  ) : IClientRepository
{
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

    if (tagFilter.Pending)
    {
      query = query.Where(c => !c.Approved);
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

  public async Task Update(Client client, bool approve = false)
  {
    try
    {
      await TryUpdate(client, approve).ConfigureAwait(false);
    }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      // a concurrent update assigned the same group meanwhile, so the groups are compared with the stored ones again
      await TryUpdate(client, approve).ConfigureAwait(false);
    }
  }

  private async Task TryUpdate(Client client, bool approve)
  {
    using var context = contextFactory();

    var clientToBeUpdated = context.Applications
      .Include(app => app.Groups)
      .First(app => !string.IsNullOrEmpty(app.ClientId) && app.ClientId == client.ClientId);

    clientToBeUpdated.DisplayName = client.DisplayName;
    clientToBeUpdated.DeviceIdentifier = client.DeviceIdentifier;
    clientToBeUpdated.Approved |= approve;

    var groupIds = client.Groups.Select(g => g.Id).ToList();
    var assignedIds = clientToBeUpdated.Groups.Select(g => g.Id).ToList();
    var addedGroups = await context.Groups
      .Where(g => groupIds.Contains(g.Id) && !assignedIds.Contains(g.Id))
      .ToListAsync()
      .ConfigureAwait(false);
    clientToBeUpdated.Groups = [.. clientToBeUpdated.Groups.Where(g => groupIds.Contains(g.Id)), .. addedGroups];

    context.OutboxMessages.Add(OutboxMessage.Create(new ClientStateUpdated(client.ClientId)));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public string? GetPublicKey(string clientId)
  {
    using var context = contextFactory();
    return context.Applications.FirstOrDefault(app => app.ClientId == clientId)?.PublicKey;
  }

  public ClientApproval? GetApproval(string clientId)
  {
    using var context = contextFactory();
    return context.Applications
      .Where(app => app.ClientId == clientId)
      .Select(app => new ClientApproval(app.Approved, (ClientConfirmation)app.Confirmation, app.ConfirmationCode, app.ShowsCode))
      .FirstOrDefault();
  }

  public async Task Confirm(string clientId)
  {
    using var context = contextFactory();
    var client = context.Applications.First(app => app.ClientId == clientId);
    client.Confirmation = (int)ClientConfirmation.Off;
    client.ConfirmationCode = null;
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task<int> CountWrongCode(string clientId)
  {
    using var context = contextFactory();
    var client = context.Applications.First(app => app.ClientId == clientId);
    client.WrongCodes++;
    await context.SaveChangesAsync().ConfigureAwait(false);
    return client.WrongCodes;
  }

  public async Task CreateClient(string clientId, string clientSecret, string b64PublicKey, string displayName, string deviceIdentifier,
    ClientConfirmation confirmation = ClientConfirmation.Off, string? code = null, bool showsCode = false)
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
      Approved = false,
      Confirmation = (int)confirmation,
      ConfirmationCode = code,
      ShowsCode = showsCode,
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

  public bool RequiresNonce(string clientId)
  {
    using var context = contextFactory();
    return context.Applications.Any(app => app.ClientId == clientId && app.NonceRequired);
  }

  public void UpdateTokenRequestDate(string clientId, bool withNonce = false)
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
    client.NonceRequired |= withNonce;
    context.SaveChanges();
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
      [.. client.Groups.Select(g => new Application.Models.ClientGroups.Group(
        g.Id, g.Name, g.IsDefault
      ))])
    {
      LastTokenRefreshDate = client.LastTokenRefreshDate,
      IsApproved = client.Approved,
      Confirmation = (ClientConfirmation)client.Confirmation,
      // an admin, who has to enter the code, must get it from the device
      ConfirmationCode = client.Confirmation == (int)ClientConfirmation.Compare && client.ShowsCode ? client.ConfirmationCode : null,
      ShowsCode = client.ShowsCode,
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
      context.OutboxMessages.Add(OutboxMessage.Create(new ClientStateUpdated(client.ClientId!)));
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
      Items = [.. groups.Select(g => new Application.Models.ClientGroups.Group(g.Id, g.Name, g.IsDefault))],
    };
  }
}
