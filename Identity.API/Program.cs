using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Identity.Application.IdentityConstants;
using Identity.Application.Services.Administration;
using Identity.Application.Services.Devices;
using Identity.Application.Types;
using Identity.Application.Utils;
using Identity.Authorization;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Extensions;
using Identity.Filters;
using Identity.Handlers;
using Identity.HostedServices;
using Identity.Infrastructure.Administration;
using Identity.Infrastructure.ClientGroups;
using Identity.Infrastructure.Devices;
using Identity.Middleware;
using Identity.Services.Authentication;
using Identity.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using Quartz;
using Rebus.Config;
using Rebus.Transport.InMem;
using ScottBrady91.AspNetCore.Identity;
using Swashbuckle.AspNetCore.SwaggerGen;
using System;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Permissions = OpenIddict.Abstractions.OpenIddictConstants.Permissions;
using static OpenIddict.Server.OpenIddictServerEvents;

#pragma warning disable CA2208 // Instantiate argument exceptions correctly
var builder = WebApplication.CreateBuilder(args);

builder.Configuration
  .AddJsonFile(builder.Environment.IsEnvironment("Test") ? "./test.appsettings.json" : "/configs/appsettings.json");

var instance = Identity.Application.IdentityConstants.Env.INSTANCE;
Console.WriteLine($"Starting up instance '{instance}'");
var serverName = builder.Configuration.GetServerName();
if (!string.IsNullOrEmpty(serverName))
{
  Console.WriteLine($"Registered clients are moved to the server '{serverName}'.");
}

// If certs do not exists create them on start. Tests use ephemeral keys instead.
if (!builder.Environment.IsEnvironment("Test"))
{
  CertificateHelper.Ensure(KeyType.Signing);
  CertificateHelper.Ensure(KeyType.Encryption);
}

#region services
// Add services to the container.
builder.Services.AddScoped<GroupExistsFilter>();
builder.Services.AddScoped<UserExistsFilter>();
builder.Services.AddScoped<TokenRegistrationFilter>();
builder.Services.AddSignalR().AddJsonProtocol();
builder.Services.AddSingleton<Identity.Sockets.RegistrationTokens>();
builder.Services.AddControllers();
if (!builder.Environment.IsEnvironment("Test"))
{
  builder.Services.AddStackExchangeRedisCache(options =>
  {
    options.Configuration = builder.Configuration.GetConnectionString("DistributedCache");
    options.InstanceName = "wekode.mml.cache";
  });
}
builder.Services.AddApiVersioning(config =>
{
  config.ApiVersionReader = new UrlSegmentApiVersionReader();
}).AddMvc().AddApiExplorer(options =>
{
  options.GroupNameFormat = "'v'VV";
  options.SubstituteApiVersionInUrl = true;
  options.SubstitutionFormat = "VV";
});
builder.Services.AddEndpointsApiExplorer();
if (builder.Environment.IsDevelopment())
{
  // configuring Swagger/OpenAPI. More at https://aka.ms/aspnetcore/swashbuckle
  builder.Services.AddSwaggerGen(config => config.EnableAnnotations());
  builder.Services.AddOptions<SwaggerGenOptions>().Configure<IApiVersionDescriptionProvider>((config, provider) =>
  {
    foreach (var description in provider.ApiVersionDescriptions)
    {
      config.SwaggerDoc(description.GroupName, new OpenApiInfo { Title = "Identity Api", Version = description.GroupName });
    }
  });
}
builder.Services.AddCors(options =>
{
  options.AddDefaultPolicy(builder =>
  {
    builder.AllowAnyOrigin()
             .AllowAnyMethod()
             .AllowAnyHeader();
  });
});

if (!builder.Environment.IsEnvironment("Test"))
{
  // Configure Rebus with RabbitMQ transport
  var mBusHost = builder.Configuration["MessageBus:Host"] ?? throw new ArgumentNullException("MessageBus:Host");
  var mBusVirtualHost = builder.Configuration["MessageBus:VirtualHost"];
  var mBusUser = builder.Configuration["MessageBus:User"] ?? throw new ArgumentNullException("MessageBus:User");
  var mBusPassword = builder.Configuration["MessageBus:Password"] ?? throw new ArgumentNullException("MessageBus:Password");

  var mBusConnection = MessageBusConnection.Create(mBusHost, mBusUser, mBusPassword, mBusVirtualHost);

  builder.Services.AddRebus(configure =>
      configure.Transport(t => t.UseRabbitMq(mBusConnection, "mml.identity.queue"))
  );
}
else
{
  // Use Rebus in-memory transport for tests to avoid external RabbitMQ dependency
  var inMemNetwork = new InMemNetwork();
  builder.Services.AddSingleton(inMemNetwork);
  builder.Services.AddRebus(config =>
    config.Transport(t => t.UseInMemoryTransport(inMemNetwork, "identity-test-queue"))
  );
}
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddHostedService<ClientStatusNotifier>();
#endregion

#region localizations
builder.Services.AddMvc().AddDataAnnotationsLocalization(options =>
{
  options.DataAnnotationLocalizerProvider = (type, factory) =>
      factory.Create(typeof(Identity.Resources.ValidationMessages));
});
#endregion

#region dbContext
builder.Services.AddDbContext<ApplicationDBContext>(options =>
{
  options.UseNpgsql(builder.Configuration.GetConnectionString("IdentityConnection"), o => o.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null));
  options.UseOpenIddict<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();
});
builder.Services.AddIdentity<IdentityUser<long>, IdentityRole<long>>(options =>
    {
      options.Password.RequiredLength = 12;
      options.Password.RequireNonAlphanumeric = false;
      options.Password.RequireDigit = false;
      options.Password.RequireLowercase = false;
      options.Password.RequireUppercase = false;
      options.ClaimsIdentity.EmailClaimType = Claims.Email;
      options.ClaimsIdentity.UserIdClaimType = Claims.Subject;
      options.ClaimsIdentity.RoleClaimType = Claims.Role;
    })
    .AddEntityFrameworkStores<ApplicationDBContext>()
    .AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o =>
       o.TokenLifespan = TimeSpan.FromMinutes(int.Parse(builder.Configuration["OpenId:TokenLifespanMinutes"] ?? "60")));
#endregion

#region authentication
builder.Services.AddQuartz(options =>
{
  options.UseSimpleTypeLoader();
  options.UseInMemoryStore();
});
builder.Services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
builder.Services.AddAuthentication(options =>
{
  options.DefaultScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
});
builder.Services.AddAuthorizationBuilder()
  .AddPolicy(Identity.Application.IdentityConstants.Roles.Admin, policy =>
  {
    policy.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
    policy.RequireAuthenticatedUser();
    policy.RequireClaim(Claims.Role, Identity.Application.IdentityConstants.Roles.Admin);
  })
  .AddPolicy(Identity.Application.IdentityConstants.Roles.Client, policy =>
  {
    policy.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
    policy.RequireAuthenticatedUser();
    policy.RequireClaim(Claims.Role, Identity.Application.IdentityConstants.Roles.Client);
  })
  .AddPolicy(Identity.Application.IdentityConstants.Scopes.IdentityInternal, policy =>
  {
    policy.RequireAuthenticatedUser();
    policy.RequireClaim(Claims.Scope, Identity.Application.IdentityConstants.Scopes.IdentityInternal);
  });

builder.Services.AddOpenIddict()
    .AddCore(options =>
    {
      options.UseEntityFrameworkCore().UseDbContext<ApplicationDBContext>().ReplaceDefaultEntities<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();
      options.UseQuartz(options =>
      {
        options.SetMinimumTokenLifespan(TimeSpan.FromDays(int.Parse(builder.Configuration["OpenId:CleanOrphanTokenDays"] ?? "1")));
        options.SetMinimumAuthorizationLifespan(TimeSpan.FromDays(int.Parse(builder.Configuration["OpenId:CleanOrphanTokenDays"] ?? "1")));
      });
    })
    .AddServer(options =>
    {
      options.AllowPasswordFlow();
      options.AllowRefreshTokenFlow();
      options.AllowClientCredentialsFlow();

      options.SetIssuer(new Uri(builder.Configuration["OpenId:Issuer"] ?? throw new ArgumentNullException("OpenId:Issuer")));
      options.SetTokenEndpointUris("api/v1.0/identity/connect/token")
             .SetUserInfoEndpointUris("api/v1.0/identity/connect/userinfo")
             .SetEndSessionEndpointUris("api/v1.0/identity/connect/logout");

      // Do not use refernce tokens. We will use jwts instead.
      options.DisableAccessTokenEncryption();

      // use reference tokens for refresh
      options.UseReferenceRefreshTokens();

      options.AddEventHandler<ApplyTokenResponseContext>(builder =>
            builder.UseSingletonHandler<ApplyTokenResponseHandler>());

      options.SetAccessTokenLifetime(TimeSpan.FromMinutes(int.Parse(builder.Configuration["OpenId:AccessTokenLifetimeMinutes"] ?? "60")));
      options.SetRefreshTokenLifetime(TimeSpan.FromMinutes(int.Parse(builder.Configuration["OpenId:RefreshTokenLifetimeMinutes"] ?? "15")));
      options.SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(int.Parse(builder.Configuration["OpenId:RefreshTokenReuseLeewaySeconds"] ?? "60")));

      if (builder.Environment.IsEnvironment("Test"))
      {
        options.AddEphemeralSigningKey();
        options.AddEphemeralEncryptionKey();
      }
      else
      {
        options.AddSigningCertificate(CertificateHelper.Load(KeyType.Signing));
        options.AddEncryptionCertificate(CertificateHelper.Load(KeyType.Encryption));
      }

      var openidBuilder = options.UseAspNetCore()
             .EnableTokenEndpointPassthrough()
             .EnableUserInfoEndpointPassthrough()
             .EnableEndSessionEndpointPassthrough();

      if (builder.Environment.IsEnvironment("Test"))
      {
        openidBuilder.DisableTransportSecurityRequirement();
      }
    })
    .AddValidation(options =>
    {
      options.UseLocalServer();
      options.UseAspNetCore();
      options.AddAudiences($"{Identity.Application.IdentityConstants.Scopes.IdentityService}/{instance?.ToLower()}");
    });
#endregion

#region dependency injection
builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());
builder.Host.ConfigureContainer<ContainerBuilder>(cBuilder =>
{
  cBuilder.RegisterType<AdminAccountService>();
  cBuilder.RegisterType<SessionService>();
  cBuilder.RegisterType<TokenPrincipalService>();
  cBuilder.RegisterType<AdminRoleService>();
  cBuilder.RegisterType<PermissionService>();
  cBuilder.RegisterType<PermissionHandler>().As<Microsoft.AspNetCore.Authorization.IAuthorizationHandler>();
  cBuilder.RegisterType<ClientApplicationService>();
  cBuilder.RegisterType<OnlineClients>().SingleInstance();
  if (!builder.Environment.IsEnvironment("Test"))
  {
    cBuilder.RegisterType<BCryptPasswordHasher<IdentityUser<long>>>().AsImplementedInterfaces();
  }

  cBuilder.RegisterType<SqlIdentityRepository>().AsImplementedInterfaces();
  cBuilder.RegisterType<SqlClientRepository>().AsImplementedInterfaces();
  cBuilder.RegisterType<SqlGroupRepository>().AsImplementedInterfaces();
  cBuilder.RegisterType<SqlRoleRepository>().AsImplementedInterfaces();

  if (!builder.Environment.IsEnvironment("Test"))
  {
    ApplicationDBContext factory()
    {
      var optionsBuilder = new DbContextOptionsBuilder<ApplicationDBContext>();
      optionsBuilder.UseNpgsql(builder.Configuration.GetConnectionString("IdentityConnection"), o => o.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null));
      optionsBuilder.UseOpenIddict<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();

      return new ApplicationDBContext(optionsBuilder.Options);
    }

    cBuilder.RegisterInstance(factory);
  }
});
#endregion

#region kestrel
builder.Services.AddTrustedForwardedHeaders(builder.Configuration);
builder.Services.AddRateLimiter(options =>
{
  options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
  foreach (var (name, (permits, window)) in RateLimits.Policies)
  {
    options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
      context.User.FindFirst(Claims.Subject)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
      _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window }));
  }
});
var tlsCert = builder.Configuration["TLS:Cert"];
var useTls = !string.IsNullOrWhiteSpace(tlsCert);
Console.WriteLine(useTls
  ? "'TLS:Cert' configured. Listening on https."
  : "No 'TLS:Cert' configured. Listening on http, TLS has to be terminated by the reverse proxy.");
builder.WebHost.ConfigureKestrel(options =>
{
  options.ListenAnyIP(5051, listenOptions =>
  {
    if (useTls)
    {
      listenOptions.UseHttps(tlsCert!, builder.Configuration["TLS:Password"]);
    }
  });
});
#endregion

var app = builder.Build();

#region db migrations
// Wait for the database on start, since it may not be ready yet when the service starts.
var startupDeadline = DateTime.UtcNow.AddSeconds(60);
var startupDelay = TimeSpan.FromSeconds(1);
while (true)
{
  try
  {
    await InitializeDatabase();
    break;
  }
  catch (Exception ex) when (TransientFailureHandler.IsTransient(ex) && DateTime.UtcNow + startupDelay < startupDeadline)
  {
    app.Logger.LogWarning("Database is not available yet, retrying in {Delay} s: {Error}", startupDelay.TotalSeconds, ex.GetBaseException().Message);
    await Task.Delay(startupDelay);
    startupDelay = TimeSpan.FromSeconds(Math.Min(startupDelay.TotalSeconds * 2, 10));
  }
}

async Task InitializeDatabase()
{
  using var serviceScope = app.Services.CreateScope();
  var db = serviceScope.ServiceProvider.GetRequiredService<ApplicationDBContext>().Database;
  if (db.IsRelational())
  {
    await db.MigrateAsync();
  }
  var roleManager = serviceScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<long>>>();
  if (!await roleManager.RoleExistsAsync(Identity.Application.IdentityConstants.Roles.Admin))
  {
    await roleManager.CreateAsync(new IdentityRole<long>(Identity.Application.IdentityConstants.Roles.Admin));
  }

  // Existing admins become superadmins on the update that introduces roles.
  await serviceScope.ServiceProvider.GetRequiredService<Identity.Application.Contracts.Administration.IRoleRepository>().EnsureSuperadmin();

  // Create api clients if not exist
  var scopeManager = serviceScope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
  if (await scopeManager.FindByNameAsync(Identity.Application.IdentityConstants.Scopes.IdentityInternal) is null)
  {
    await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
    {
      Name = Identity.Application.IdentityConstants.Scopes.IdentityInternal,
      Resources =
      {
           $"{Identity.Application.IdentityConstants.Scopes.IdentityService}/{instance?.ToLower()}"
      }
    });
  }

  var manager = serviceScope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
  var apiClientsSection = app.Configuration.GetSection("ApiClients");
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
          Permissions.Prefixes.Scope + Identity.Application.IdentityConstants.Scopes.IdentityInternal,
        }
      });
    }
  }
}
#endregion

#region middleware configuration
app.UseForwardedHeaders();
app.UseTransientFailureHandling();
app.UseApiKeyValidation();
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
  app.UseSwagger();
  app.UseSwaggerUI(config =>
  {
    foreach (var description in app.DescribeApiVersions())
    {
      config.SwaggerEndpoint($"/swagger/{description.GroupName}/swagger.json", $"Identity API {description.GroupName}");
    }
  });
  app.UseDeveloperExceptionPage();
}

var supportedCultures = new[] { "en", "en_US", "de", "de_DE", "ru", "ru_RU" };
var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture(supportedCultures[0])
    .AddSupportedCultures(supportedCultures)
    .AddSupportedUICultures(supportedCultures);

app.UseRequestLocalization(localizationOptions);
if (useTls)
{
  app.UseHttpsRedirection();
}
app.UseRouting();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapHub<RegisterClientHub>("/hub/client");
app.MapHub<ClientStatusHub>("/hub/client/status");
#endregion

app.Run();
#pragma warning restore CA2208 // Instantiate argument exceptions correctly
