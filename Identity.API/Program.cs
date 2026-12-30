using Autofac;
using Autofac.Extensions.DependencyInjection;
using Identity.Application.IdentityConstants;
using Identity.Application.Types;
using Identity.Application.Utils;
using Identity.DBContext;
using Identity.Extensions;
using Identity.Filters;
using Identity.HostedServices;
using Identity.Middleware;
using Identity.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;

var builder = WebApplication.CreateBuilder(args);
var isTest = builder.Environment.IsEnvironment("Test");
builder.Configuration.AddJsonFile(isTest ? "./test.appsettings.json" : "/configs/appsettings.json");

Console.WriteLine($"Starting up instance '{Env.INSTANCE}'");
var serverName = builder.Configuration.GetServerName();
if (!string.IsNullOrEmpty(serverName))
{
  Console.WriteLine($"Registered clients are moved to the server '{serverName}'.");
}

// If certs do not exists create them on start. Tests use ephemeral keys instead.
if (!isTest)
{
  CertificateHelper.Ensure(KeyType.Signing);
  CertificateHelper.Ensure(KeyType.Encryption);
}

builder.Services.AddScoped<GroupExistsFilter>();
builder.Services.AddScoped<UserExistsFilter>();
builder.Services.AddScoped<TokenRegistrationFilter>();
builder.Services.AddSignalR().AddJsonProtocol();
builder.Services.AddSingleton<RegistrationTokens>();
if (!isTest)
{
  builder.Services.AddStackExchangeRedisCache(options =>
  {
    options.Configuration = builder.Configuration.GetConnectionString("DistributedCache");
    options.InstanceName = "wekode.mml.cache";
  });
}
builder.Services.AddVersionedApi(builder.Environment);
builder.Services.AddMessageBus(builder.Configuration, builder.Environment);
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddHostedService<ClientStatusNotifier>();
builder.Services.AddDbContext<ApplicationDBContext>(options => options.UseIdentityDatabase(builder.Configuration.GetConnectionString("IdentityConnection")));
builder.Services.AddAdminAccounts(builder.Configuration);
builder.Services.AddAccessPolicies();
builder.Services.AddTokenServer(builder.Configuration, builder.Environment);
builder.Services.AddTrustedForwardedHeaders(builder.Configuration);
builder.Services.AddRequestLimits();
builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());
builder.Host.ConfigureContainer<ContainerBuilder>(container => container.RegisterIdentity(builder.Configuration, builder.Environment));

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

var app = builder.Build();
await app.Services.InitializeDatabase(app.Configuration, app.Logger);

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

app.Run();
