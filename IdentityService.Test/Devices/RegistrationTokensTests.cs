using Identity.Sockets;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Devices;

public class RegistrationTokensTests
{
  private const string Connection = "connection";
  private readonly MemoryDistributedCache cache = new(Options.Create(new MemoryDistributedCacheOptions()));

  private static RegistrationTokens Create(IDistributedCache cache)
  {
    var hub = new Mock<IHubContext<RegisterClientHub>> { DefaultValue = DefaultValue.Mock };
    return new RegistrationTokens(new ConfigurationBuilder().Build(), cache, hub.Object, NullLogger<RegistrationTokens>.Instance);
  }

  private Task<string?> Cached(string key) => cache.GetStringAsync(key, TestContext.Current.CancellationToken);

  [Fact]
  public async Task Renew_ReplacesTheTokenOfTheConnection()
  {
    var tokens = Create(cache);
    Assert.True(await tokens.Renew(Connection, true));
    var first = await Cached(Connection);

    Assert.True(await tokens.Renew(Connection, false));
    var second = await Cached(Connection);

    Assert.NotEqual(first, second);
    Assert.Null(await tokens.Redeem(first!));
    Assert.Equal(Connection, await tokens.Redeem(second!));
  }

  [Fact]
  public async Task Renew_AfterDisconnect_CreatesNoToken()
  {
    var tokens = Create(cache);
    await tokens.Renew(Connection, true);
    var token = await Cached(Connection);

    await tokens.Remove(Connection);

    Assert.Null(await tokens.Redeem(token!));
    Assert.False(await tokens.Renew(Connection, false));
    Assert.Null(await Cached(Connection));
  }

  [Fact]
  public async Task Redeem_OnlyOneRegistrationUsesTheToken()
  {
    var tokens = Create(cache);
    await tokens.Renew(Connection, true);
    var token = (await Cached(Connection))!;

    var redeemed = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => tokens.Redeem(token))));

    Assert.Single(redeemed, Connection);
    Assert.Null(await tokens.Redeem(Connection));
  }

  [Fact]
  public async Task Renew_EveryEntryExpires()
  {
    var options = new List<TimeSpan?>();
    var stored = new Mock<IDistributedCache>();
    stored.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()))
      .Callback((string _, byte[] _, DistributedCacheEntryOptions o, CancellationToken _) => options.Add(o.AbsoluteExpirationRelativeToNow));

    await Create(stored.Object).Renew(Connection, true);

    Assert.Equal([TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1)], options);
  }

  [Fact]
  public async Task Run_UnavailableCache_KeepsRunning()
  {
    var unavailable = new Mock<IDistributedCache>();
    unavailable.Setup(c => c.GetAsync(Connection, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Cache is not available."));

    var running = Create(unavailable.Object).Run(Connection);

    await Assert.ThrowsAsync<TimeoutException>(() => running.WaitAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));
    unavailable.Verify(c => c.GetAsync(Connection, It.IsAny<CancellationToken>()), Times.Once);
  }
}
