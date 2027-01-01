using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Middleware;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using System;
using System.Threading.Tasks;
using Permissions = OpenIddict.Abstractions.OpenIddictConstants.Permissions;

namespace Identity.Extensions;

/// <summary>
/// Connects to the database and prepares it on startup.
/// </summary>
public static class DatabaseStartup
{
  private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
  private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

  /// <summary>
  /// Uses the database with the given connection.
  /// </summary>
  /// <param name="options">The options of the context.</param>
  /// <param name="connectionString">The connection to the database.</param>
  public static void UseIdentityDatabase(this DbContextOptionsBuilder options, string? connectionString)
  {
    options.UseNpgsql(connectionString, o => o.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null));
    options.UseOpenIddict<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();
  }

  /// <summary>
  /// Migrates the database and creates missing roles and api clients. Waits for the database, which may start later than this service.
  /// </summary>
  /// <param name="services">The services.</param>
  /// <param name="configuration">The configuration with the api clients.</param>
  /// <param name="logger">Logger for failed attempts.</param>
  public static async Task InitializeDatabase(this IServiceProvider services, IConfiguration configuration, ILogger logger)
  {
    var deadline = DateTime.UtcNow + Timeout;
    var delay = TimeSpan.FromSeconds(1);
    while (true)
    {
      try
      {
        await Initialize(services, configuration);
        return;
      }
      catch (Exception ex) when (TransientFailureHandler.IsTransient(ex) && DateTime.UtcNow + delay < deadline)
      {
        logger.LogWarning("Database is not available yet, retrying in {Delay} s: {Error}", delay.TotalSeconds, ex.GetBaseException().Message);
        await Task.Delay(delay);
        delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxRetryDelay.TotalSeconds));
      }
    }
  }

  private static async Task Initialize(IServiceProvider services, IConfiguration configuration)
  {
    using var serviceScope = services.CreateScope();
    var db = serviceScope.ServiceProvider.GetRequiredService<ApplicationDBContext>().Database;
    if (db.IsRelational())
    {
      await db.MigrateAsync();
    }
    var roleManager = serviceScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<long>>>();
    if (!await roleManager.RoleExistsAsync(Roles.Admin))
    {
      await roleManager.CreateAsync(new IdentityRole<long>(Roles.Admin));
    }

    // Existing admins become superadmins on the update that introduces roles.
    await serviceScope.ServiceProvider.GetRequiredService<IRoleRepository>().EnsureSuperadmin();

    // Create api clients if not exist
    var scopeManager = serviceScope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
    if (await scopeManager.FindByNameAsync(Scopes.IdentityInternal) is null)
    {
      await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
      {
        Name = Scopes.IdentityInternal,
        Resources =
        {
             $"{Scopes.IdentityService}/{Env.INSTANCE.ToLower()}"
        }
      });
    }

    var manager = serviceScope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
    var apiClientsSection = configuration.GetSection("ApiClients");
    foreach (IConfigurationSection apiClient in apiClientsSection.GetChildren())
    {
      var id = apiClient.GetValue<string>("ClientId");
      var secret = apiClient.GetValue<string>("ClientSecret");
      if (await manager.FindByClientIdAsync(id!) is null)
      {
        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
          ClientId = id,
          ClientSecret = secret,
          Permissions =
          {
            Permissions.Endpoints.Token,
            Permissions.GrantTypes.ClientCredentials,
            Permissions.Prefixes.Scope + Scopes.IdentityInternal,
          }
        });
      }
    }
  }
}
