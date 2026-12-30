using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Identity.Application.IdentityConstants;
using Identity.Application.Utils;
using Identity.Resources;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using Rebus.Config;
using Rebus.Transport.InMem;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Threading.RateLimiting;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Identity.Extensions;

/// <summary>
/// Registers the services of the api: controllers, documentation, limits and message bus.
/// </summary>
public static class ApiServiceExtensions
{
  /// <summary>
  /// Adds the controllers with versioned routes, translated validation messages and, in development, their documentation.
  /// </summary>
  /// <param name="services">The services.</param>
  /// <param name="environment">The environment of the service.</param>
  public static void AddVersionedApi(this IServiceCollection services, IWebHostEnvironment environment)
  {
    services.AddControllers();
    services.AddApiVersioning(config =>
    {
      config.ApiVersionReader = new UrlSegmentApiVersionReader();
    }).AddMvc().AddApiExplorer(options =>
    {
      options.GroupNameFormat = "'v'VV";
      options.SubstituteApiVersionInUrl = true;
      options.SubstitutionFormat = "VV";
    });
    services.AddEndpointsApiExplorer();
    if (environment.IsDevelopment())
    {
      // configuring Swagger/OpenAPI. More at https://aka.ms/aspnetcore/swashbuckle
      services.AddSwaggerGen(config => config.EnableAnnotations());
      services.AddOptions<SwaggerGenOptions>().Configure<IApiVersionDescriptionProvider>((config, provider) =>
      {
        foreach (var description in provider.ApiVersionDescriptions)
        {
          config.SwaggerDoc(description.GroupName, new OpenApiInfo { Title = "Identity Api", Version = description.GroupName });
        }
      });
    }
    services.AddCors(options =>
    {
      options.AddDefaultPolicy(builder =>
      {
        builder.AllowAnyOrigin()
                 .AllowAnyMethod()
                 .AllowAnyHeader();
      });
    });
    services.AddMvc().AddDataAnnotationsLocalization(options =>
    {
      options.DataAnnotationLocalizerProvider = (type, factory) =>
          factory.Create(typeof(ValidationMessages));
    });
  }

  /// <summary>
  /// Limits the requests of a client per time to the endpoints with one of the <see cref="RateLimits.Policies"/>.
  /// </summary>
  /// <param name="services">The services.</param>
  public static void AddRequestLimits(this IServiceCollection services)
  {
    services.AddRateLimiter(options =>
    {
      options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
      foreach (var (name, (permits, window)) in RateLimits.Policies)
      {
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
          context.User.FindFirst(Claims.Subject)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
          _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window }));
      }
    });
  }

  /// <summary>
  /// Adds the message bus. Tests use one in memory.
  /// </summary>
  /// <param name="services">The services.</param>
  /// <param name="configuration">The configuration of the message bus.</param>
  /// <param name="environment">The environment of the service.</param>
  public static void AddMessageBus(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
  {
    if (!environment.IsEnvironment("Test"))
    {
      // Configure Rebus with RabbitMQ transport
      var mBusHost = configuration.GetRequired("MessageBus:Host");
      var mBusVirtualHost = configuration["MessageBus:VirtualHost"];
      var mBusUser = configuration.GetRequired("MessageBus:User");
      var mBusPassword = configuration.GetRequired("MessageBus:Password");

      var mBusConnection = MessageBusConnection.Create(mBusHost, mBusUser, mBusPassword, mBusVirtualHost);

      services.AddRebus(configure =>
          configure.Transport(t => t.UseRabbitMq(mBusConnection, "mml.identity.queue"))
      );
    }
    else
    {
      // Use Rebus in-memory transport for tests to avoid external RabbitMQ dependency
      var inMemNetwork = new InMemNetwork();
      services.AddSingleton(inMemNetwork);
      services.AddRebus(config =>
        config.Transport(t => t.UseInMemoryTransport(inMemNetwork, "identity-test-queue"))
      );
    }
  }
}
