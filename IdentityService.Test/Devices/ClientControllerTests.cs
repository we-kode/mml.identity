using Identity.Application.Contracts.Devices;
using Identity.Application.Models.Devices;
using Identity.Extensions;
using Identity.Sockets;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Devices
{
  public class ClientControllerTests
  {
    private readonly HttpClient client;
    private readonly WebApplicationFactory<Program> application;
    private string refreshToken = "";

    public ClientControllerTests()
    {
      application = TestApplication.Build();
      client = application.CreateClient();
      client.DefaultRequestHeaders.Add("App-Key", "abc");
      Authorize().GetAwaiter().GetResult();
    }

    private async Task Authorize()
    {
      // send auth request
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "password"),
        new("client_id", "testClient"),
        new("scope", "offline_access"),
        new("username", TestApplication.UserName),
        new("password", TestApplication.Password)
      };

      // set tokens
      var response = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      var result = await response.Content.ReadAsStringAsync();
      dynamic token = JObject.Parse(result);
      refreshToken = token.refresh_token;
      string accessToken = token.access_token;
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    }

    [Fact]
    public async Task Heartbeat_IsOnlyAcceptedFromClients()
    {
      var content = new StringContent("{\"listening\": true}", Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v2.0/identity/client/heartbeat", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);

      var request = new HttpRequestMessage(HttpMethod.Post, "/api/v2.0/identity/client/heartbeat") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
      using var anonymous = application.CreateClient();
      result = await anonymous.SendAsync(request, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
    }

    [Fact]
    public async Task Consent_IsStoredForTheAuthenticatedClientOnly()
    {
      const string url = "/api/v2.0/identity/client/consent";
      StringContent Answer(string answeredAt = "2026-12-26T10:00:00Z") => new($"{{\"version\": 1, \"onlineStatus\": true, \"favoriteBackup\": false, \"settingsBackup\": true, \"statistics\": false, \"answeredAt\": \"{answeredAt}\"}}", Encoding.UTF8, "application/json");
      Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(url, Answer(), TestContext.Current.CancellationToken)).StatusCode);
      using var anonymous = application.CreateClient();
      Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(url, Answer(), TestContext.Current.CancellationToken)).StatusCode);

      using var scope = application.Services.CreateScope();
      var repository = scope.ServiceProvider.GetRequiredService<IClientRepository>();
      using var device = await CreateDevice(application, repository, "consentClient");

      var incomplete = new StringContent("{\"version\": 1, \"onlineStatus\": true}", Encoding.UTF8, "application/json");
      Assert.Equal(HttpStatusCode.BadRequest, (await device.PostAsync(url, incomplete, TestContext.Current.CancellationToken)).StatusCode);
      Assert.Empty(repository.GetClientData("consentClient")!.Consents);

      Assert.Equal(HttpStatusCode.NoContent, (await device.PostAsync(url, Answer("2999-01-01T00:00:00Z"), TestContext.Current.CancellationToken)).StatusCode);
      var stored = Assert.Single(repository.GetClientData("consentClient")!.Consents);
      Assert.Equal((1, true, false, true, false), (stored.Version, stored.OnlineStatus, stored.FavoriteBackup, stored.SettingsBackup, stored.Statistics));
      Assert.Equal(stored.RecordedAt, stored.AnsweredAt);
    }

    // creates a registered device and returns a http client authenticated as this device
    private static async Task<HttpClient> CreateDevice(WebApplicationFactory<Program> app, IClientRepository repository, string clientId)
    {
      var http = app.CreateClient();
      http.DefaultRequestHeaders.Add("App-Key", "def");
      using var rsa = RSA.Create();
      await repository.CreateClient(clientId, "secret", Convert.ToBase64String(rsa.ExportRSAPublicKey()), "ads", "apple");
      var signatureString = $"{{\"grant_type\":\"client_credentials\",\"client_id\":\"{clientId}\",\"client_secret\":\"secret\"}}";
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "client_credentials"),
        new("client_id", clientId),
        new("client_secret", "secret"),
        new("code_challenge", Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(signatureString), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1)))
      };
      var response = await http.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      dynamic token = JObject.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
      http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string)token.access_token);
      return http;
    }

    [Fact]
    public async Task StatusHub_IsReachableBelowTheClientHubPath()
    {
      var result = await client.PostAsync("/hub/client/status/negotiate?negotiateVersion=1", null, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);

      using var anonymous = application.CreateClient();
      result = await anonymous.PostAsync("/hub/client/status/negotiate?negotiateVersion=1", null, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
    }

    [Fact]
    public async Task Test_ClientUpdate()
    {
      // update existing client
      var clientId = Guid.NewGuid();
      var payload = $"{{\"clientId\": \"{clientId}\", \"displayName\": \"abc\", \"deviceIdentifier\": \"apple\", \"groups\": []}}";
      var content = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v1.0/identity/client", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);

      using var scope = application.Services.CreateScope();
      var scopedServices = scope.ServiceProvider;
      var clientRepository = scopedServices.GetRequiredService<IClientRepository>();
      await clientRepository.CreateClient(clientId.ToString(), "123", "test", "ads", "iphone");

      result = await client.PostAsync("/api/v1.0/identity/client", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);
      Assert.Contains(clientRepository.ListClients(new()).Items, client => client.DisplayName == "abc");
    }

    [Fact]
    public async Task Test_DeleteClients()
    {
      var result = await client.DeleteAsync($"/api/v1.0/identity/client/abc", TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);

      using var scope = application.Services.CreateScope();
      var scopedServices = scope.ServiceProvider;
      var clientRepository = scopedServices.GetRequiredService<IClientRepository>();
      await clientRepository.CreateClient("clientToDelete", "123", "test", "ads", "apple");
      result = await client.DeleteAsync($"/api/v1.0/identity/client/clientToDelete", TestContext.Current.CancellationToken);
      result.EnsureSuccessStatusCode();

      Assert.Equal(0, clientRepository.ListClients(new TagFilter(), "clientToDelete").TotalCount);
    }

    [Fact]
    public async Task Test_DeleteList()
    {
      using var scope = application.Services.CreateScope();
      var scopedServices = scope.ServiceProvider;
      var clientRepository = scopedServices.GetRequiredService<IClientRepository>();
      await clientRepository.CreateClient("clientToDelete", "123", "test", "ads", "apple");
      await clientRepository.CreateClient("clientToDelete2", "123", "test", "ads", "apple");
      await clientRepository.CreateClient("clientToDelete3", "123", "test", "ads", "apple");

      var payload = $"[ \"clientToDelete\",\"clientToDelete2\",\"clientToDelete3\"]";
      var uContent = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync($"/api/v1.0/identity/client/deleteList", uContent, TestContext.Current.CancellationToken);
      Assert.True(result.IsSuccessStatusCode);

      Assert.DoesNotContain(clientRepository.ListClients(new TagFilter()).Items, u => u.ClientId == "clientToDelete" || u.ClientId == "clientToDelete2" || u.ClientId == "clientToDelete3");
    }

    [Fact]
    public async Task Test_RegisterClient()
    {
      var someRandomString = Convert.ToBase64String(Encoding.UTF8.GetBytes("somerandomstring"));
      var payload = $"{{\"base64PublicKey\": \"{someRandomString}\", \"displayName\": \"abc\", \"deviceIdentifier\": \"iphone\"}}";
      var content = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v1.0/identity/client/register/abcdef", content, TestContext.Current.CancellationToken);
      var hubFinished = false;
      var apiFinished = false;
      Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
      result = await client.PostAsync("/api/v1.0/identity/client/register/abcdef?conId=other", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);

      string token = string.Empty;
      var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hub/client", options =>
            {
              options.HttpMessageHandlerFactory = _ => application.Server.CreateHandler();
              options.Headers.Add("App-Key", "abc");
              options.Headers.Add("Authorization", client.DefaultRequestHeaders.Authorization!.ToString());
              options.CloseTimeout = TimeSpan.FromMinutes(5);
            })
            .Build();
      connection.On<RegistrationInformation>("REGISTER_TOKEN_UPDATED", t =>
      {
        Assert.False(string.IsNullOrEmpty(t.Token));
        Assert.Equal("def", t.AppKey);
        token = t.Token;
      });
      connection.On<string>("CLIENT_REGISTERED", clientId =>
      {
        Assert.True(Guid.TryParse(clientId, out Guid _));
        hubFinished = true;
      });
      await connection.StartAsync(TestContext.Current.CancellationToken);
      await connection.InvokeAsync("SubscribeToClientRegistration", TestContext.Current.CancellationToken);
      await Task.Delay(100, TestContext.Current.CancellationToken);
      while (string.IsNullOrEmpty(token))
      {
        await Task.Delay(100, TestContext.Current.CancellationToken);
      }
      result = await client.PostAsync($"/api/v1.0/identity/client/register/{token}", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);

      var rsa = RSA.Create();
      var pubKey = rsa.ExportRSAPublicKey();
      payload = $"{{\"base64PublicKey\": \"{Convert.ToBase64String(pubKey)}\", \"displayName\": \"abc\", \"deviceIdentifier\": \"iphone\"}}";
      content = new StringContent(payload, Encoding.UTF8, "application/json");
      result = await client.PostAsync($"/api/v1.0/identity/client/register/{token}", content, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
      token = "";
      while (string.IsNullOrEmpty(token))
      {
        await Task.Delay(100, TestContext.Current.CancellationToken);
      }
      result = await client.PostAsync($"/api/v1.0/identity/client/register/{token}", content, TestContext.Current.CancellationToken);
      var appClient = JsonConvert.DeserializeObject<ApplicationClient>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
      Assert.NotNull(appClient);
      Assert.False(string.IsNullOrEmpty(appClient!.ClientSecret));
      Assert.False(string.IsNullOrEmpty(appClient!.ClientId));
      apiFinished = true;
      while (!apiFinished && !hubFinished)
      {
        await Task.Delay(100, TestContext.Current.CancellationToken);
      }
      await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Test_AuthorizeClient()
    {
      client.DefaultRequestHeaders.Remove("App-Key");
      client.DefaultRequestHeaders.Add("App-Key", "def");
      client.DefaultRequestHeaders.Remove("Authorization");

      using var scope = application.Services.CreateScope();
      var scopedServices = scope.ServiceProvider;
      var clientRepository = scopedServices.GetRequiredService<IClientRepository>();
      await clientRepository.CreateClient("testClient1", "testSecret1", "", "ads", "apple");

      // send auth request
      // try to auth without signature
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "client_credentials"),
        new("client_id", "testClient1"),
        new("client_secret", "testSecret1")
      };

      // set tokens
      var result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);

      RSA rsa = RSA.Create();
      var pubKey = rsa.ExportRSAPublicKey();
      await clientRepository.CreateClient("testClient2", "testSecret2", Convert.ToBase64String(pubKey), "ads", "apple");

      // auth valid signature
      var clientTokenRequestDateOld = clientRepository.GetClient("testClient2").LastTokenRefreshDate;
      var signatureString = "{\"grant_type\":\"client_credentials\",\"client_id\":\"testClient2\",\"client_secret\":\"testSecret2\"}";
      payload =
      [
        new KeyValuePair<string, string>("grant_type", "client_credentials"),
        new KeyValuePair<string, string>("client_id", "testClient2"),
        new KeyValuePair<string, string>("client_secret", "testSecret2"),
      ];
      var signature = new KeyValuePair<string, string>("code_challenge", Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(signatureString), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1)));
      payload.Add(signature);
      var tokenResult = await (await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
      dynamic token = JObject.Parse(tokenResult);
      string accessToken = token.access_token;
      Assert.False(string.IsNullOrEmpty(accessToken));
      var clientTokenRequestDateUpdated = clientRepository.GetClient("testClient2").LastTokenRefreshDate;
      Assert.True(clientTokenRequestDateUpdated > clientTokenRequestDateOld);

      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
      var resultList = await client.GetAsync("/api/v1.0/identity/client/list", TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Forbidden, resultList.StatusCode);

      // try with invalid signature
      payload.Remove(signature);
      payload.Add(new KeyValuePair<string, string>("code_challenge", Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes("random string"), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))));
      result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);

      // try with a signature, which is not encoded
      payload[^1] = new KeyValuePair<string, string>("code_challenge", "no base64!");
      result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
    }

    [Theory]
    [InlineData(null, null, "1.0")]
    [InlineData("media.example.com", "media.example.com", "2.0")]
    public async Task Test_ServerName(string? serverName, string? expected, string apiVersion)
    {
      var app = TestApplication.Build(serverName);
      using var scope = app.Services.CreateScope();
      var clientRepository = scope.ServiceProvider.GetRequiredService<IClientRepository>();
      using var http = await CreateDevice(app, clientRepository, "serverNameClient");

      dynamic registered = JObject.Parse(await http.GetStringAsync($"/api/v{apiVersion}/identity/client", TestContext.Current.CancellationToken));
      Assert.True((bool)registered.registered);
      Assert.Equal(expected, (string?)registered.serverName);
    }

    [Theory]
    [InlineData("1.0", HttpStatusCode.Forbidden)]
    [InlineData("2.0", HttpStatusCode.Forbidden)]
    [InlineData("3.0", HttpStatusCode.NotFound)]
    public async Task Test_RegisterClient_ApiVersion(string apiVersion, HttpStatusCode expected)
    {
      var content = new StringContent("{\"base64PublicKey\": \"abc\", \"displayName\": \"abc\", \"deviceIdentifier\": \"iphone\"}", Encoding.UTF8, "application/json");
      var result = await client.PostAsync($"/api/v{apiVersion}/identity/client/register/abcdef", content, TestContext.Current.CancellationToken);
      Assert.Equal(expected, result.StatusCode);
    }

    [Theory]
    [InlineData("media.example.com:5050", "media.example.com:5050")]
    [InlineData(" media.example.com ", "media.example.com")]
    [InlineData("", null)]
    public void Test_GetServerName_Valid(string value, string? expected)
    {
      var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [ServerNameExtensions.SERVER_NAME] = value }).Build();
      Assert.Equal(expected, configuration.GetServerName());
    }

    [Theory]
    [InlineData("https://media.example.com")]
    [InlineData("media.example.com/api")]
    [InlineData("media.example.com:443")]
    [InlineData("user@media.example.com")]
    [InlineData("media example.com")]
    public void Test_GetServerName_Invalid(string value)
    {
      var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [ServerNameExtensions.SERVER_NAME] = value }).Build();
      Assert.Throws<InvalidOperationException>(() => configuration.GetServerName());
    }
  }
}
