using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Administration;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Administration;
using Identity.Application.Services.Devices;
using Identity.DBContext;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test;

/// <summary>
/// Attacks on the login of admins and devices and the compatibility with registered devices.
/// </summary>
public sealed class SecurityTests : IDisposable
{
  private readonly WebApplicationFactory<Program> application = TestApplication.Build();
  private readonly RSA rsa = RSA.Create(2048);

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  public void Dispose()
  {
    rsa.Dispose();
    application.Dispose();
  }

  [Fact]
  public async Task OldApp_KeepsItsRegistration()
  {
    var device = await Register();

    for (var i = 0; i < 3; i++)
    {
      Assert.Equal(HttpStatusCode.OK, (await Token(Signed(device, null))).Status);
    }
  }

  [Fact]
  public async Task Registration_WaitsForTheApproval()
  {
    var admin = Client((string)(await Token(Login(TestApplication.Password))).Body!["access_token"]!);
    StringContent Json(object value) => new(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json");
    Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync("/api/v1.0/identity/settings/registration", Json(new { confirmation = "enter" }), Ct)).StatusCode);
    Assert.Contains("\"enter\"", await admin.GetStringAsync("/api/v1.0/identity/settings/registration", Ct));

    var device = await Register();
    var url = $"/api/v1.0/identity/client/{device.ClientId}";
    var token = (string)(await Token(Signed(device, await Nonce()))).Body!["access_token"]!;
    var state = await Get(token, "/api/v2.0/identity/client");
    Assert.True((bool)state["registered"]!);
    Assert.False((bool)state["approved"]!);
    var code = (string)state["confirmationCode"]!;

    var client = JObject.Parse(await admin.GetStringAsync(url, Ct));
    Assert.Equal((false, "enter"), ((bool)client["isApproved"]!, (string)client["confirmation"]!));
    Assert.Null((string?)client["confirmationCode"]);
    var save = new { clientId = device.ClientId, displayName = "Device", deviceIdentifier = "Phone", groups = Array.Empty<object>() };
    var refused = await admin.PostAsync("/api/v1.0/identity/client", Json(save), Ct);
    Assert.Equal((HttpStatusCode.Conflict, "CONFIRMATION_REQUIRED"), (refused.StatusCode, await refused.Content.ReadAsStringAsync(Ct)));

    var wrong = await admin.PostAsync($"{url}/confirm", Json(new { code = "wrong" }), Ct);
    Assert.Equal((HttpStatusCode.BadRequest, "WRONG_CODE"), (wrong.StatusCode, await wrong.Content.ReadAsStringAsync(Ct)));
    Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{url}/confirm", Json(new { code }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/v1.0/identity/client", Json(save), Ct)).StatusCode);

    state = await Get(token, "/api/v2.0/identity/client");
    Assert.True((bool)state["approved"]!);
    Assert.Null((string?)state["confirmationCode"]);
  }

  [Fact]
  public async Task CapturedTokenRequest_IsWorthless()
  {
    var device = await Register();
    var old = Signed(device, null);
    Assert.Equal(HttpStatusCode.OK, (await Token(old)).Status);

    var captured = Signed(device, await Nonce());
    var (status, body) = await Token(captured);
    Assert.Equal(HttpStatusCode.OK, status);
    var info = await Get((string)body!["access_token"]!, "/api/v2.0/identity/client");
    Assert.True((bool)info["registered"]!);
    Assert.NotNull((string?)info["connectionKey"]);

    // neither answer may be 401, because the app removes its registration then
    Assert.Equal((HttpStatusCode.BadRequest, "invalid_nonce"), await Refused(captured));
    Assert.Equal((HttpStatusCode.BadRequest, "nonce_required"), await Refused(old));
    Assert.Equal(HttpStatusCode.OK, (await Token(Signed(device, await Nonce()))).Status);
  }

  [Fact]
  public async Task NonceWithoutValidSignature_IsRefused()
  {
    var device = await Register();
    var request = Signed(device, await Nonce());
    request["client_nonce"] = await Nonce();

    Assert.Equal(HttpStatusCode.Unauthorized, (await Token(request)).Status);
    Assert.Equal(HttpStatusCode.OK, (await Token(Signed(device, null))).Status);
  }

  [Fact]
  public async Task FailedLogins_AreThrottled_ButNotDevices()
  {
    var device = await Register();
    for (var i = 0; i < LoginLimits.FreeAttempts; i++)
    {
      Assert.Equal(HttpStatusCode.Unauthorized, (await Token(Login("wrong-password"))).Status);
    }

    using var client = Client();
    var result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(Login(TestApplication.Password)), Ct);
    Assert.Equal(HttpStatusCode.TooManyRequests, result.StatusCode);
    Assert.True(result.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    Assert.Equal(HttpStatusCode.OK, (await Token(Signed(device, null))).Status);
  }

  [Fact]
  public async Task PasswordChange_EndsAllOtherSessions()
  {
    var own = (await Token(Login(TestApplication.Password))).Body!;
    var stolen = (await Token(Login(TestApplication.Password))).Body!;
    using var client = Client((string)own["access_token"]!);

    var change = JsonConvert.SerializeObject(new { name = TestApplication.UserName, oldPassword = TestApplication.Password, newPassword = "another-password" });
    Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1.0/identity/user", new StringContent(change, Encoding.UTF8, "application/json"), Ct)).StatusCode);

    using var thief = Client((string)stolen["access_token"]!);
    Assert.Equal(HttpStatusCode.Unauthorized, (await thief.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
    Assert.NotEqual(HttpStatusCode.OK, (await Token(Refresh(stolen))).Status);
    Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await Token(Refresh(own))).Status);
  }

  [Fact]
  public async Task Assign_ReportsEachClient()
  {
    var device = await Register();
    using var scope = application.Services.CreateScope();
    var factory = scope.ServiceProvider.GetRequiredService<Func<ApplicationDBContext>>();
    using var context = factory();
    var before = context.OutboxMessages.Count();

    scope.ServiceProvider.GetRequiredService<IClientRepository>().Assign([device.ClientId], [], []);

    Assert.Equal(before + 1, context.OutboxMessages.Count());
  }

  [Fact]
  public async Task ConnectionSettings_SignTheServerOfTheAdmin()
  {
    var token = (string)(await Token(Login(TestApplication.Password))).Body!["access_token"]!;

    var settings = await Get(token, "/api/v1.0/identity/client/connection_settings?serverName=media.example.com");
    Assert.Null((string?)settings["serverName"]);
    Assert.NotNull((string?)settings["signature"]);

    // older admin apps send no server name
    settings = await Get(token, "/api/v1.0/identity/client/connection_settings");
    Assert.Null((string?)settings["signature"]);
    Assert.Equal("def", (string?)settings["apiKey"]);
  }

  private async Task<ApplicationClient> Register()
  {
    using var scope = application.Services.CreateScope();
    return (await scope.ServiceProvider.GetRequiredService<ClientApplicationService>().CreateClient(Convert.ToBase64String(rsa.ExportRSAPublicKey()), "Device", "Phone", showsCode: true))!;
  }

  private Dictionary<string, string> Signed(ApplicationClient device, string? nonce)
  {
    var signedNonce = nonce == null ? string.Empty : $",\"client_nonce\":\"{nonce}\"";
    var content = $"{{\"grant_type\":\"client_credentials\",\"client_id\":\"{device.ClientId}\",\"client_secret\":\"{device.ClientSecret}\"{signedNonce}}}";
    var request = new Dictionary<string, string>
    {
      ["grant_type"] = "client_credentials",
      ["client_id"] = device.ClientId,
      ["client_secret"] = device.ClientSecret,
      ["code_challenge"] = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1)),
    };
    if (nonce != null)
    {
      request["client_nonce"] = nonce;
    }

    return request;
  }

  private static Dictionary<string, string> Login(string password) => new()
  {
    ["grant_type"] = "password",
    ["client_id"] = "testClient",
    ["scope"] = "offline_access",
    ["username"] = TestApplication.UserName,
    ["password"] = password,
  };

  private static Dictionary<string, string> Refresh(JObject tokens) => new()
  {
    ["grant_type"] = "refresh_token",
    ["client_id"] = "testClient",
    ["scope"] = "offline_access",
    ["refresh_token"] = (string)tokens["refresh_token"]!,
  };

  private async Task<string> Nonce() => (string)(await Get(null, "/api/v2.0/identity/client/nonce"))["nonce"]!;

  private async Task<(HttpStatusCode, string?)> Refused(Dictionary<string, string> request)
  {
    var (status, body) = await Token(request);
    return (status, (string?)body?["error"]);
  }

  private async Task<(HttpStatusCode Status, JObject? Body)> Token(Dictionary<string, string> request)
  {
    using var client = Client();
    var result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(request), Ct);
    var body = await result.Content.ReadAsStringAsync(Ct);
    return (result.StatusCode, body.StartsWith('{') ? JObject.Parse(body) : null);
  }

  private async Task<JObject> Get(string? token, string url)
  {
    using var client = Client(token);
    return JObject.Parse(await client.GetStringAsync(url, Ct));
  }

  private HttpClient Client(string? token = null)
  {
    var client = application.CreateClient();
    client.DefaultRequestHeaders.Add("App-Key", "abc");
    if (token != null)
    {
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    return client;
  }
}
