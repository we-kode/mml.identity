using Identity.Application.IdentityConstants;
using Identity.Application.Types;
using Identity.Application.Utils;
using Identity.DBContext;
using Identity.DBContext.Models;
using Identity.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenIddict.Validation.AspNetCore;
using Quartz;
using System;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;
using Scopes = Identity.Application.IdentityConstants.Scopes;

namespace Identity.Extensions;

/// <summary>
/// Registers the accounts of admins, the login and the authorization.
/// </summary>
public static class AuthServiceExtensions
{
  /// <summary>
  /// Adds the accounts of admins and the rules for their passwords.
  /// </summary>
  /// <param name="services">The services.</param>
  /// <param name="configuration">The configuration of the service.</param>
  public static void AddAdminAccounts(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddIdentity<IdentityUser<long>, IdentityRole<long>>(options =>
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
    services.Configure<DataProtectionTokenProviderOptions>(o =>
           o.TokenLifespan = TimeSpan.FromMinutes(configuration.GetNumber("OpenId:TokenLifespanMinutes", 60)));
  }

  /// <summary>
  /// Adds the policies for admins, clients and backend services.
  /// </summary>
  /// <param name="services">The services.</param>
  public static void AddAccessPolicies(this IServiceCollection services)
  {
    services.AddAuthentication(options =>
    {
      options.DefaultScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
    });
    services.AddAuthorizationBuilder()
      .AddPolicy(Roles.Admin, policy => RequireRole(policy, Roles.Admin))
      .AddPolicy(Roles.Client, policy => RequireRole(policy, Roles.Client))
      .AddPolicy(Scopes.IdentityInternal, policy =>
      {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(Claims.Scope, Scopes.IdentityInternal);
      });
  }

  /// <summary>
  /// Adds the server, which issues and validates tokens, and the regular removal of expired ones. Tests use temporary keys.
  /// </summary>
  /// <param name="services">The services.</param>
  /// <param name="configuration">The configuration of the service.</param>
  /// <param name="environment">The environment of the service.</param>
  public static void AddTokenServer(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
  {
    services.AddQuartz(options =>
    {
      options.UseSimpleTypeLoader();
      options.UseInMemoryStore();
    });
    services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
    services.AddOpenIddict()
        .AddCore(options =>
        {
          options.UseEntityFrameworkCore().UseDbContext<ApplicationDBContext>().ReplaceDefaultEntities<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();
          options.UseQuartz(options =>
          {
            options.SetMinimumTokenLifespan(TimeSpan.FromDays(configuration.GetNumber("OpenId:CleanOrphanTokenDays", 1)));
            options.SetMinimumAuthorizationLifespan(TimeSpan.FromDays(configuration.GetNumber("OpenId:CleanOrphanTokenDays", 1)));
          });
        })
        .AddServer(options =>
        {
          options.AllowPasswordFlow();
          options.AllowRefreshTokenFlow();
          options.AllowClientCredentialsFlow();

          options.SetIssuer(new Uri(configuration.GetRequired("OpenId:Issuer")));
          options.SetTokenEndpointUris("api/v1.0/identity/connect/token")
                 .SetUserInfoEndpointUris("api/v1.0/identity/connect/userinfo")
                 .SetEndSessionEndpointUris("api/v1.0/identity/connect/logout");

          // Do not use reference tokens. We will use jwts instead.
          options.DisableAccessTokenEncryption();

          // use reference tokens for refresh
          options.UseReferenceRefreshTokens();

          options.AddEventHandler<ApplyTokenResponseContext>(builder =>
                builder.UseSingletonHandler<ApplyTokenResponseHandler>());

          options.SetAccessTokenLifetime(TimeSpan.FromMinutes(configuration.GetNumber("OpenId:AccessTokenLifetimeMinutes", 60)));
          options.SetRefreshTokenLifetime(TimeSpan.FromMinutes(configuration.GetNumber("OpenId:RefreshTokenLifetimeMinutes", 15)));
          options.SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(configuration.GetNumber("OpenId:RefreshTokenReuseLeewaySeconds", 60)));

          if (environment.IsEnvironment("Test"))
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

          if (environment.IsEnvironment("Test"))
          {
            openidBuilder.DisableTransportSecurityRequirement();
          }
        })
        .AddValidation(options =>
        {
          options.UseLocalServer();
          // access tokens of ended sessions are refused before they expire
          options.EnableAuthorizationEntryValidation();
          options.UseAspNetCore();
          options.AddAudiences($"{Scopes.IdentityService}/{Env.INSTANCE.ToLower()}");
        });
  }

  private static void RequireRole(AuthorizationPolicyBuilder policy, string role)
  {
    policy.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
    policy.RequireAuthenticatedUser();
    policy.RequireClaim(Claims.Role, role);
  }
}
