using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.HostedServices;
using Messages.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Rebus.Bus;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test;

public class OutboxDispatcherTests
{
  private readonly DbContextOptions<ApplicationDBContext> options = new DbContextOptionsBuilder<ApplicationDBContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
  private readonly Mock<IBus> bus = new();
  private readonly List<object> published = [];

  public OutboxDispatcherTests()
  {
    bus.Setup(b => b.Publish(It.IsAny<object>(), It.IsAny<IDictionary<string, string>>()))
      .Callback<object, IDictionary<string, string>>((message, _) => published.Add(message))
      .Returns(Task.CompletedTask);
  }

  [Fact]
  public async Task Dispatch_PublishesInOrderAndDeletesMessages()
  {
    var groupId = Guid.NewGuid();
    Queue(OutboxMessage.Create(new GroupCreated(groupId, "group", true)), OutboxMessage.Create(new ClientStateUpdated("client")));

    var count = await Dispatch();

    Assert.Equal(2, count);
    var created = Assert.IsType<GroupCreated>(published[0]);
    Assert.Equal((groupId, "group", true), (created.Id, created.Name, created.IsDefault));
    Assert.Equal("client", Assert.IsType<ClientStateUpdated>(published[1]).ClientId);
    using var context = new ApplicationDBContext(options);
    Assert.Empty(context.OutboxMessages);
  }

  [Fact]
  public async Task Dispatch_KeepsMessagesAndStopsBatchWhenPublishFails()
  {
    var failing = Guid.NewGuid();
    Queue(
      OutboxMessage.Create(new GroupDeleted(Guid.NewGuid())),
      OutboxMessage.Create(new GroupDeleted(failing)),
      OutboxMessage.Create(new ClientStateUpdated("client")));
    bus.Setup(b => b.Publish(It.Is<object>(m => m is GroupDeleted && ((GroupDeleted)m).Id == failing), It.IsAny<IDictionary<string, string>>()))
      .ThrowsAsync(new InvalidOperationException("bus down"));

    var count = await Dispatch();

    Assert.Equal(1, count);
    Assert.Single(published);
    using (var context = new ApplicationDBContext(options))
    {
      var remaining = context.OutboxMessages.OrderBy(m => m.Id).ToList();
      Assert.Equal(2, remaining.Count);
      Assert.Equal((1, "bus down"), (remaining[0].Attempts, remaining[0].LastError));
      Assert.Equal(0, remaining[1].Attempts);
    }

    bus.Setup(b => b.Publish(It.IsAny<object>(), It.IsAny<IDictionary<string, string>>()))
      .Callback<object, IDictionary<string, string>>((message, _) => published.Add(message))
      .Returns(Task.CompletedTask);

    Assert.Equal(2, await Dispatch());
    Assert.Equal(failing, Assert.IsType<GroupDeleted>(published[1]).Id);
    Assert.IsType<ClientStateUpdated>(published[2]);
  }

  [Fact]
  public async Task Dispatch_MarksUnknownTypeAndContinues()
  {
    Queue(new OutboxMessage { Type = "System.Diagnostics.Process", Payload = "{}", CreatedAt = DateTime.UtcNow }, OutboxMessage.Create(new ClientStateUpdated("client")));

    Assert.Equal(1, await Dispatch());
    Assert.Equal(0, await Dispatch());

    Assert.IsType<ClientStateUpdated>(Assert.Single(published));
    using var context = new ApplicationDBContext(options);
    var skipped = Assert.Single(context.OutboxMessages);
    Assert.Equal(OutboxDispatcher.UndispatchableMarker, skipped.Attempts);
    Assert.NotNull(skipped.LastError);
  }

  [Fact]
  public async Task RemoveExpiredUndispatchable_RemovesOnlyExpiredMarkedMessages()
  {
    var now = DateTime.UtcNow;
    Queue(
      new OutboxMessage { Type = "expired", Payload = "{}", CreatedAt = now.AddDays(-31), Attempts = OutboxDispatcher.UndispatchableMarker },
      new OutboxMessage { Type = "recent", Payload = "{}", CreatedAt = now.AddDays(-1), Attempts = OutboxDispatcher.UndispatchableMarker },
      new OutboxMessage { Type = "pending", Payload = "{}", CreatedAt = now.AddDays(-31), Attempts = 5 });

    var removed = await OutboxDispatcher.RemoveExpiredUndispatchable(() => new ApplicationDBContext(options), now - OutboxDispatcher.UndispatchableRetention, TestContext.Current.CancellationToken);

    Assert.Equal(1, removed);
    using var context = new ApplicationDBContext(options);
    Assert.Equal(["pending", "recent"], context.OutboxMessages.Select(m => m.Type).OrderBy(t => t).ToArray());
  }

  private void Queue(params OutboxMessage[] messages)
  {
    using var context = new ApplicationDBContext(options);
    context.OutboxMessages.AddRange(messages);
    context.SaveChanges();
  }

  private Task<int> Dispatch() =>
    OutboxDispatcher.Dispatch(() => new ApplicationDBContext(options), bus.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
}
