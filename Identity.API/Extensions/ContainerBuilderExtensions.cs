using Autofac;
using Identity.Application.Services.Administration;
using Identity.Application.Services.Devices;
using Identity.Authorization;
using Identity.DBContext;
using Identity.Infrastructure;
using Identity.Infrastructure.Administration;
using Identity.Infrastructure.ClientGroups;
using Identity.Infrastructure.Devices;
using Identity.Services.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ScottBrady91.AspNetCore.Identity;
using System;

namespace Identity.Extensions;

/// <summary>
/// Registers the services and repositories.
/// </summary>
public static class ContainerBuilderExtensions
{
  /// <summary>
  /// Registers the services and repositories. Tests use their own database and password hashes.
  /// </summary>
  /// <param name="cBuilder">The container.</param>
  /// <param name="configuration">The configuration with the connection to the database.</param>
  /// <param name="environment">The environment of the service.</param>
  public static void RegisterIdentity(this ContainerBuilder cBuilder, IConfiguration configuration, IWebHostEnvironment environment)
  {
    cBuilder.RegisterType<AdminAccountService>();
    cBuilder.RegisterType<SessionService>();
    cBuilder.RegisterType<TokenPrincipalService>();
    cBuilder.RegisterType<AdminRoleService>();
    cBuilder.RegisterType<PermissionService>();
    cBuilder.RegisterType<PermissionHandler>().As<IAuthorizationHandler>();
    cBuilder.RegisterType<ClientApplicationService>();
    cBuilder.RegisterType<OnlineClients>().SingleInstance();
    cBuilder.RegisterInstance(TimeProvider.System).As<TimeProvider>();
    cBuilder.RegisterType<TokenNonces>().SingleInstance();
    cBuilder.RegisterType<LoginThrottle>().SingleInstance();

    cBuilder.RegisterType<SqlIdentityRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlClientRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlClientDataRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlClientStatisticsRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlGroupRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlSettingRepository>().AsImplementedInterfaces();
    cBuilder.RegisterType<SqlRoleRepository>().AsImplementedInterfaces();

    if (environment.IsEnvironment("Test"))
    {
      cBuilder.RegisterInstance(ConnectionSigner.Create());
      return;
    }

    cBuilder.RegisterInstance(ConnectionSigner.Load());

    cBuilder.RegisterType<BCryptPasswordHasher<IdentityUser<long>>>().AsImplementedInterfaces();

    ApplicationDBContext factory()
    {
      var optionsBuilder = new DbContextOptionsBuilder<ApplicationDBContext>();
      optionsBuilder.UseIdentityDatabase(configuration.GetConnectionString("IdentityConnection"));
      return new ApplicationDBContext(optionsBuilder.Options);
    }

    cBuilder.RegisterInstance(factory);
  }
}
