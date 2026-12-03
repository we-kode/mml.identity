using Identity.Application.Contracts;
using Identity.Application.Services;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Moq;
using Messages.Events;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityService.Test;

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
    IClientRepository repository = new SqlClientRepository(() => new ApplicationDBContext(options), Mock.Of<IGroupRepository>(), online);

    var all = repository.ListClients(new TagFilter());
    Assert.Equal([(false, false), (true, true)], all.Items.Select(c => (c.IsOnline, c.IsListening)));

    var onlineOnly = repository.ListClients(new TagFilter { Online = true });
    Assert.Equal("tablet", Assert.Single(onlineOnly.Items).ClientId);
    Assert.Equal(1, onlineOnly.TotalCount);
  }

  private static void AssertQueued(ApplicationDBContext context, string clientId)
  {
    var message = Assert.Single(context.OutboxMessages);
    Assert.Equal(typeof(ClientStateUpdated).FullName, message.Type);
    Assert.Equal(clientId, JsonSerializer.Deserialize<ClientStateUpdated>(message.Payload)!.ClientId);
  }

  private static DbContextOptions<ApplicationDBContext> CreateOptions() =>
    new DbContextOptionsBuilder<ApplicationDBContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

  private static SqlClientRepository CreateRepository(string storedHash, DbContextOptions<ApplicationDBContext>? options = null)
  {
    options ??= CreateOptions();
    using (var context = new ApplicationDBContext(options))
    {
      context.Applications.Add(new OpenIddictClientApplication { Id = "1", ClientId = "media", ClientSecret = storedHash, ClientType = ClientTypes.Confidential });
      context.SaveChanges();
    }

    return new SqlClientRepository(() => new ApplicationDBContext(options), Mock.Of<IGroupRepository>(), new OnlineClients());
  }
}
