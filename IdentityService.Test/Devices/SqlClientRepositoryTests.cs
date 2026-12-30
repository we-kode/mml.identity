using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Application.Types.Devices;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Infrastructure.Devices;
using Messages.Events;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityService.Test.Devices;

public class SqlClientRepositoryTests
{
  private const string Secret = "legacy-client-secret";

  [Theory]
  [InlineData("AQAAAAEACSfAAAAAEL20p4YFo//dcgxzwTXYVaWTgPs+VQqCcR8lxtLZPq38DTbYKHZ/CPt34NncQJu8gw==")] // CryptoHelper 4.0.0
  [InlineData("AQAAAAEAACcQAAAAEFdBCcrJgM1IskzVRE+F7+8iCqnM7fPKfZZtGOZ7VCG/N02nCANw2Mf2Hee7UUbtIQ==")] // CryptoHelper 3.0.2
  public void IsApiClient_VerifiesSecretHashedByPreviousVersions(string storedHash)
  {
    var repository = CreateRepository(storedHash);

    Assert.True(repository.IsApiClient("media", Secret));
    Assert.False(repository.IsApiClient("media", "wrong-secret"));
  }

  [Fact]
  public void IsApiClient_RejectsUnknownClient()
  {
    var repository = CreateRepository("AQAAAAEACSfAAAAAEL20p4YFo//dcgxzwTXYVaWTgPs+VQqCcR8lxtLZPq38DTbYKHZ/CPt34NncQJu8gw==");

    Assert.False(repository.IsApiClient("unknown", Secret));
  }

  [Fact]
  public async Task DeleteClient_QueuesClientStateUpdatedInOutbox()
  {
    var options = CreateOptions();
    var repository = CreateRepository("hash", options);

    await repository.DeleteClient("media");

    using var context = new ApplicationDBContext(options);
    Assert.Empty(context.Applications);
    AssertQueued(context, "media");
  }

  [Fact]
  public async Task CreateClient_QueuesClientStateUpdatedInOutbox()
  {
    var options = CreateOptions();
    var repository = CreateRepository("hash", options);

    await repository.CreateClient("new-client", "secret", "key", "device", "identifier");

    using var context = new ApplicationDBContext(options);
    Assert.True(context.Applications.Any(app => app.ClientId == "new-client"));
    AssertQueued(context, "new-client");
  }

  [Fact]
  public void ListClients_MarksAndFiltersOnlineClients()
  {
    var options = CreateOptions();
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.AddRange(
        new OpenIddictClientApplication { Id = "2", ClientId = "phone", DisplayName = "Phone", DeviceIdentifier = "phone", Permissions = "[]" },
        new OpenIddictClientApplication { Id = "3", ClientId = "tablet", DisplayName = "Tablet", DeviceIdentifier = "tablet", Permissions = "[]" });
      context.SaveChanges();
    }

    var online = new OnlineClients();
    online.Seen("tablet", true, DateTime.UtcNow);
    IClientRepository repository = new SqlClientRepository(() => new ApplicationDBContext(options), online);

    var all = repository.ListClients(new TagFilter());
    Assert.Equal([(false, false), (true, true)], all.Items.Select(c => (c.IsOnline, c.IsListening)));

    var onlineOnly = repository.ListClients(new TagFilter { Online = true });
    Assert.Equal("tablet", Assert.Single(onlineOnly.Items).ClientId);
    Assert.Equal(1, onlineOnly.TotalCount);
  }

  [Fact]
  public void ListClients_InvertedGroups_ReturnsClientsInNoneOfThem()
  {
    var options = CreateOptions();
    var choir = new Identity.DBContext.Models.Group { Id = Guid.NewGuid(), Name = "Choir" };
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.AddRange(
        new OpenIddictClientApplication { Id = "2", ClientId = "phone", DisplayName = "Phone", DeviceIdentifier = "phone", Permissions = "[]", Groups = [choir] },
        new OpenIddictClientApplication { Id = "3", ClientId = "tablet", DisplayName = "Tablet", DeviceIdentifier = "tablet", Permissions = "[]" });
      context.SaveChanges();
    }

    IClientRepository repository = new SqlClientRepository(() => new ApplicationDBContext(options), new OnlineClients());

    Assert.Equal("phone", Assert.Single(repository.ListClients(new TagFilter { Groups = [choir.Id] }).Items).ClientId);
    Assert.Equal("tablet", Assert.Single(repository.ListClients(new TagFilter { Groups = [choir.Id], Inverted = ["groups"] }).Items).ClientId);
  }

  [Theory]
  [InlineData(false, ClientActivityKind.DeletedByAdmin)]
  [InlineData(true, ClientActivityKind.DeletedByClient)]
  public async Task DeleteClient_EndsOnlineStatusAndCountsReason(bool byClient, ClientActivityKind kind)
  {
    var options = CreateOptions();
    var online = new OnlineClients();
    online.Seen("phone", false, DateTime.UtcNow);
    var repository = CreateDeviceRepository(options, online);

    await repository.DeleteClient("phone", byClient);

    Assert.False(online.Online(DateTime.UtcNow).ContainsKey("phone"));
    using var context = new ApplicationDBContext(options);
    Assert.Equal((int)kind, Assert.Single(context.ClientActivities).Kind);
  }

  [Fact]
  public async Task DeleteClient_DoesNotCountApiClients()
  {
    var options = CreateOptions();
    var repository = CreateRepository("hash", options);

    await repository.DeleteClient("media");

    using var context = new ApplicationDBContext(options);
    Assert.Empty(context.ClientActivities);
  }

  [Fact]
  public async Task CreateClient_CountsRegistrationWithoutClient()
  {
    var options = CreateOptions();
    var repository = CreateRepository("hash", options);

    await repository.CreateClient("new-client", "secret", "key", "device", "identifier");

    using var context = new ApplicationDBContext(options);
    var activity = Assert.Single(context.ClientActivities);
    Assert.Equal((int)ClientActivityKind.Registered, activity.Kind);
    Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), activity.Day);
  }

  [Fact]
  public void UpdateTokenRequestDate_CountsActiveOncePerDay()
  {
    var options = CreateOptions();
    var repository = CreateDeviceRepository(options);

    repository.UpdateTokenRequestDate("phone");
    repository.UpdateTokenRequestDate("phone");

    using var context = new ApplicationDBContext(options);
    Assert.Equal((int)ClientActivityKind.Active, Assert.Single(context.ClientActivities).Kind);
  }

  [Fact]
  public void GetStatistics_CalculatesTotalsBackwards()
  {
    var options = CreateOptions();
    var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    var repository = CreateDeviceRepository(options, lastTokenRefresh: now.AddDays(-40));
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.Add(new OpenIddictClientApplication { Id = "3", ClientId = "tablet", DeviceIdentifier = "iPad13,1", Permissions = "[]", LastTokenRefreshDate = now.AddDays(-1) });
      context.ClientActivities.AddRange(
        Activity(new DateOnly(2026, 12, 8), ClientActivityKind.Registered),
        Activity(new DateOnly(2026, 12, 8), ClientActivityKind.Registered),
        Activity(new DateOnly(2026, 12, 9), ClientActivityKind.DeletedByClient),
        Activity(new DateOnly(2026, 12, 9), ClientActivityKind.Active),
        Activity(new DateOnly(2026, 12, 10), ClientActivityKind.Registered));
      context.SaveChanges();
    }

    var statistics = new SqlClientStatisticsRepository(() => new ApplicationDBContext(options)).GetStatistics(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9), now);

    Assert.Equal(2, statistics.Total);
    Assert.Equal(1, statistics.Active);
    Assert.Equal((1, 1), (statistics.Ios, statistics.Android));
    Assert.Equal(new DateOnly(2026, 12, 9), statistics.CountedSince);
    Assert.Equal(
      [new ClientStatisticsDay(new DateOnly(2026, 12, 8), 2, 2, 0, 0, 0), new ClientStatisticsDay(new DateOnly(2026, 12, 9), 1, 0, 0, 1, 1)],
      statistics.Days);
  }

  [Fact]
  public async Task SaveConsent_KeepsOnlyTheLatestAnswers()
  {
    var options = CreateOptions();
    CreateDeviceRepository(options);
    var repository = CreateDataRepository(options);
    var now = DateTime.UtcNow;
    for (var i = 0; i < ConsentLimits.MaxEntries + 5; i++)
    {
      await repository.SaveConsent("phone", new ClientConsentData(1, i % 2 == 0, true, true, true, now.AddMinutes(i), now));
    }

    var consents = repository.GetClientData("phone")!.Consents;
    Assert.Equal(ConsentLimits.MaxEntries, consents.Count);
    Assert.Equal(now.AddMinutes(ConsentLimits.MaxEntries + 4), consents[0].AnsweredAt);
  }

  [Fact]
  public async Task GetStatistics_CountsAllClientsSharingTheirPlaysExceptRefusals()
  {
    var options = CreateOptions();
    var repository = CreateDeviceRepository(options);
    await repository.CreateClient("agreed", "secret", "key", "a", "a");
    await repository.CreateClient("withdrawn", "secret", "key", "b", "b");
    var now = DateTime.UtcNow;
    var consent = new ClientConsentData(1, true, true, true, true, now, now);
    var data = CreateDataRepository(options);
    await data.SaveConsent("agreed", consent with { Statistics = false });
    await data.SaveConsent("agreed", consent);
    await data.SaveConsent("withdrawn", consent);
    await data.SaveConsent("withdrawn", consent with { Statistics = false });

    var today = DateOnly.FromDateTime(now);
    var statistics = new SqlClientStatisticsRepository(() => new ApplicationDBContext(options)).GetStatistics(today, today, now);

    Assert.Equal((3, 2), (statistics.Total, statistics.SharingStatistics));
  }

  [Fact]
  public void GetClientData_ReturnsOwnDataOrNull()
  {
    var options = CreateOptions();
    CreateDeviceRepository(options);
    var repository = CreateDataRepository(options);

    var data = repository.GetClientData("phone");

    Assert.NotNull(data);
    Assert.Equal(("phone", "Phone", "phone"), (data.ClientId, data.DisplayName, data.DeviceIdentifier));
    Assert.Null(repository.GetClientData("unknown"));
  }

  [Fact]
  public async Task SaveConsent_StoresOnlyChangedAnswersAndDeletesThemWithTheClient()
  {
    var options = CreateOptions();
    var repository = CreateDeviceRepository(options);
    var data = CreateDataRepository(options);
    var now = DateTime.UtcNow;
    var agreed = new ClientConsentData(1, true, true, true, true, now, now);
    var changed = agreed with { Statistics = false, AnsweredAt = now.AddMinutes(1) };

    Assert.True(await data.SaveConsent("phone", agreed));
    Assert.True(await data.SaveConsent("phone", agreed with { AnsweredAt = now.AddSeconds(5) }));
    Assert.True(await data.SaveConsent("phone", changed));
    Assert.False(await data.SaveConsent("unknown", agreed));
    Assert.Equal([changed, agreed], data.GetClientData("phone")!.Consents);

    await repository.DeleteClient("phone");

    using var context = new ApplicationDBContext(options);
    Assert.Empty(context.ClientConsents);
  }

  [Fact]
  public async Task Update_AssignsTheGroupAgain_WhenAConcurrentUpdateAssignedItFirst()
  {
    var options = CreateOptions();
    var group = Guid.NewGuid();
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.Add(new OpenIddictClientApplication { Id = "2", ClientId = "phone", DisplayName = "Phone", DeviceIdentifier = "phone", Permissions = "[]" });
      context.Set<Identity.DBContext.Models.Group>().Add(new Identity.DBContext.Models.Group { Id = group, Name = "Family" });
      context.SaveChanges();
    }

    var contexts = 0;
    var repository = new SqlClientRepository(
      () => ++contexts == 1 ? new FailingOnceContext(options) : new ApplicationDBContext(options),
      new OnlineClients());

    await repository.Update(new Client("phone", "Phone", "phone", [new Identity.Application.Models.ClientGroups.Group(group, "Family", false)]));

    using var check = new ApplicationDBContext(options);
    var phone = check.Applications.Include(app => app.Groups).Single(app => app.ClientId == "phone");
    Assert.Equal([group], phone.Groups.Select(g => g.Id));
    Assert.Equal(2, contexts);
  }

  [Fact]
  public async Task Update_KeepsTheStoredGroup_WhenTheRequestContainsOutdatedValues()
  {
    var options = CreateOptions();
    var repository = CreateDeviceRepository(options);
    var group = Guid.NewGuid();
    using (var context = new ApplicationDBContext(options))
    {
      context.Groups.Add(new Identity.DBContext.Models.Group { Id = group, Name = "Family", IsDefault = true });
      context.SaveChanges();
    }

    await repository.Update(new Client("phone", "Phone", "phone", [new Identity.Application.Models.ClientGroups.Group(group, "Old name", false)]));

    using var check = new ApplicationDBContext(options);
    var stored = Assert.Single(check.Groups.Include(g => g.Clients));
    Assert.Equal(("Family", true), (stored.Name, stored.IsDefault));
    Assert.Equal("phone", Assert.Single(stored.Clients).ClientId);
  }

  // fails like a concurrent update, which assigned the same group first
  private sealed class FailingOnceContext(DbContextOptions<ApplicationDBContext> options) : ApplicationDBContext(options)
  {
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
      throw new DbUpdateException("duplicate", new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));
  }

  private static ClientActivity Activity(DateOnly day, ClientActivityKind kind) => new() { Day = day, Kind = (int)kind };

  private static SqlClientRepository CreateDeviceRepository(DbContextOptions<ApplicationDBContext> options, OnlineClients? online = null, DateTime lastTokenRefresh = default)
  {
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.Add(new OpenIddictClientApplication { Id = "2", ClientId = "phone", DisplayName = "Phone", DeviceIdentifier = "phone", Permissions = "[]", LastTokenRefreshDate = lastTokenRefresh });
      context.SaveChanges();
    }

    return new SqlClientRepository(() => new ApplicationDBContext(options), online ?? new OnlineClients());
  }

  private static void AssertQueued(ApplicationDBContext context, string clientId)
  {
    var message = Assert.Single(context.OutboxMessages);
    Assert.Equal(typeof(ClientStateUpdated).FullName, message.Type);
    Assert.Equal(clientId, JsonSerializer.Deserialize<ClientStateUpdated>(message.Payload)!.ClientId);
  }

  private static DbContextOptions<ApplicationDBContext> CreateOptions() =>
    new DbContextOptionsBuilder<ApplicationDBContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

  private static SqlClientDataRepository CreateDataRepository(DbContextOptions<ApplicationDBContext> options) => new(() => new ApplicationDBContext(options));

  private static SqlClientRepository CreateRepository(string storedHash, DbContextOptions<ApplicationDBContext>? options = null)
  {
    options ??= CreateOptions();
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.Add(new OpenIddictClientApplication { Id = "1", ClientId = "media", ClientSecret = storedHash, ClientType = ClientTypes.Confidential });
      context.SaveChanges();
    }

    return new SqlClientRepository(() => new ApplicationDBContext(options), new OnlineClients());
  }
}
