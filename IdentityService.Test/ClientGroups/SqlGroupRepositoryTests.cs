using Identity.DBContext;
using Identity.Infrastructure.ClientGroups;
using Messages.Events;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.ClientGroups;

public class SqlGroupRepositoryTests
{
  private readonly DbContextOptions<ApplicationDBContext> options = new DbContextOptionsBuilder<ApplicationDBContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

  [Fact]
  public async Task CreateUpdateDeleteGroup_QueueEventsInOutboxInOrder()
  {
    var repository = new SqlGroupRepository(() => new ApplicationDBContext(options));

    var group = await repository.CreateNewGroup("group", true);
    await repository.UpdateGroup(new Identity.Application.Models.ClientGroups.Group(group.Id, "renamed", false));
    await repository.DeleteGroup(group.Id);

    using var context = new ApplicationDBContext(options);
    Assert.Empty(context.Groups);
    var messages = context.OutboxMessages.OrderBy(m => m.Id).ToList();
    Assert.Equal([typeof(GroupCreated).FullName, typeof(GroupUpdated).FullName, typeof(GroupDeleted).FullName], messages.Select(m => m.Type));

    var created = JsonSerializer.Deserialize<GroupCreated>(messages[0].Payload)!;
    Assert.Equal((group.Id, "group", true), (created.Id, created.Name, created.IsDefault));
    var updated = JsonSerializer.Deserialize<GroupUpdated>(messages[1].Payload)!;
    Assert.Equal((group.Id, "renamed", false), (updated.Id, updated.Name, updated.IsDefault));
    Assert.Equal(group.Id, JsonSerializer.Deserialize<GroupDeleted>(messages[2].Payload)!.Id);
  }
}
