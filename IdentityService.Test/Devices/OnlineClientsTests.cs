using Identity.Application.Services.Devices;
using System;
using Xunit;

namespace IdentityService.Test.Devices;

public class OnlineClientsTests
{
  private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

  [Fact]
  public void Online_ReturnsClientsWithRecentHeartbeat()
  {
    var clients = new OnlineClients();
    clients.Seen("listening", true, Now);
    clients.Seen("idle", false, Now.AddSeconds(-60));
    clients.Seen("expired", true, Now - OnlineClients.Timeout - TimeSpan.FromSeconds(1));

    var online = clients.Online(Now);

    Assert.Equal(2, online.Count);
    Assert.True(online["listening"]);
    Assert.False(online["idle"]);
  }

  [Fact]
  public void Changed_IsRaisedOnlyWhenTheStatusChanges()
  {
    var clients = new OnlineClients();
    var changes = new System.Collections.Generic.List<(string, bool, bool)>();
    clients.Changed += (id, online, listening) => changes.Add((id, online, listening));

    clients.Seen("client", false, Now);
    clients.Seen("client", false, Now.AddSeconds(30));
    clients.Seen("client", true, Now.AddSeconds(31));
    clients.Expire(Now.AddSeconds(60));
    clients.Expire(Now.AddSeconds(31) + OnlineClients.Timeout + TimeSpan.FromSeconds(1));
    clients.Remove("client");

    Assert.Equal([("client", true, false), ("client", true, true), ("client", false, false)], changes);
  }

  [Fact]
  public void Remove_EndsTheOnlineStateAtOnce()
  {
    var clients = new OnlineClients();
    clients.Seen("client", false, Now);
    clients.Remove("client");

    Assert.Empty(clients.Online(Now));
  }
}
