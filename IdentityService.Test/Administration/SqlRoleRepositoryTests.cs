using Identity.Application.IdentityConstants;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Infrastructure.Administration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Administration;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable IDENTITY_TEST_DATABASE. Every test
/// creates and drops its own database.
/// </summary>
public sealed class SqlRoleRepositoryTests : IAsyncLifetime
{
  private const string MigrationBeforeRoles = "20261215135718_ADD_ClientActivity";
  private static readonly string? Server = Environment.GetEnvironmentVariable("IDENTITY_TEST_DATABASE");
  private string connection = string.Empty;
  private SqlRoleRepository repository = null!;

  private ApplicationDBContext Context() => new(new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql(connection).Options);

  public async ValueTask InitializeAsync()
  {
    Assert.SkipWhen(string.IsNullOrEmpty(Server), "IDENTITY_TEST_DATABASE is not set.");

    // A database of the previous version with two admins and one user without the admin role.
    connection = new NpgsqlConnectionStringBuilder(Server) { Database = $"identity_test_{Guid.NewGuid():N}" }.ConnectionString;
    repository = new SqlRoleRepository(Context);
    using var context = Context();
    await context.Database.MigrateAsync(MigrationBeforeRoles, TestContext.Current.CancellationToken);
    context.Roles.Add(new IdentityRole<long>(Roles.Admin) { Id = 1, NormalizedName = "ADMIN" });
    context.Users.AddRange(new[] { 1L, 2L, 3L }.Select(id => new IdentityUser<long> { Id = id, UserName = $"u{id}", NormalizedUserName = $"U{id}" }));
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    context.UserRoles.AddRange(new[] { 1L, 2L }.Select(id => new IdentityUserRole<long> { UserId = id, RoleId = 1 }));
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    await context.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('identity_role', 'id'), 10)", TestContext.Current.CancellationToken);

    await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    await repository.EnsureSuperadmin();
  }

  public async ValueTask DisposeAsync()
  {
    if (string.IsNullOrEmpty(connection))
    {
      return;
    }

    NpgsqlConnection.ClearAllPools();
    using var context = Context();
    await context.Database.EnsureDeletedAsync();
  }

  [Fact]
  public async Task Upgrade_MakesExistingAdminsSuperadmins_OnlyOnce()
  {
    Assert.True((await repository.GetPermissions(1)).IsSuperadmin);
    Assert.True((await repository.GetPermissions(2)).HasAny(Permissions.Records.Delete));
    Assert.Empty((await repository.GetPermissions(3)).Permissions);

    Assert.True(await repository.SetUserRoles(2, []));
    await repository.EnsureSuperadmin();

    Assert.False((await repository.GetPermissions(2)).IsSuperadmin);
    Assert.Equal(1, await repository.CountSuperadmins());
    Assert.Equal(1, repository.ListRoles(null).TotalCount);
  }

  [Fact]
  public async Task Superadmins_WithdrawnAtTheSameTime_KeepOne()
  {
    var superadmin = await repository.GetSuperadminRoleId();
    for (var i = 0; i < 25; i++)
    {
      var results = await Task.WhenAll(
        Task.Run(() => repository.SetUserRoles(1, [])),
        Task.Run(() => repository.SetUserRoles(2, [])));

      Assert.Single(results, true);
      Assert.Equal(1, await repository.CountSuperadmins());
      await repository.SetUserRoles(1, [superadmin]);
      await repository.SetUserRoles(2, [superadmin]);
    }
  }

  [Fact]
  public async Task Roles_AreListedChangedAndDeleted()
  {
    var viewer = await repository.CreateRole("Viewer", [Permissions.Records.View, Permissions.Groups.View]);
    var editor = await repository.CreateRole("Editor", [Permissions.Records.View, Permissions.Records.Edit]);
    await repository.SetUserRoles(2, [viewer.Id, editor.Id, 1]);

    Assert.Equal([Roles.Superadmin, "Editor", "Viewer"], repository.ListRoles(null, 0, -1).Items.Select(r => r.Name));
    Assert.Equal("Viewer", Assert.Single(repository.ListRoles("view").Items).Name);
    Assert.True(await repository.RoleExists(" viewer "));
    Assert.Equal(["Editor", "Viewer"], (await repository.GetUserRoles(2)).Select(r => r.Name));
    Assert.Equal(3, (await repository.GetPermissions(2)).Permissions.Count);

    await repository.UpdateRole(viewer.Id, "Guest", [Permissions.Statistics.View]);
    Assert.True((await repository.GetPermissions(2)).HasAny(Permissions.Statistics.View));
    Assert.False((await repository.GetPermissions(2)).HasAny(Permissions.Groups.View));

    await repository.DeleteRole(viewer.Id);
    Assert.Null(await repository.GetRole(viewer.Id));
    Assert.Equal(["Editor"], (await repository.GetUserRoles(2)).Select(r => r.Name));
  }

  [Fact]
  public async Task Settings_AreDeletedWithTheAdmin()
  {
    using var context = Context();
    context.AdminSettings.Add(new AdminSetting { UserId = 2, Payload = "{\"language\": \"de\"}", UpdatedAt = DateTime.UtcNow });
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);

    await context.Users.Where(u => u.Id == 2).ExecuteDeleteAsync(TestContext.Current.CancellationToken);

    Assert.Empty(await context.AdminSettings.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
  }
}
