using Identity.Application.Models.Administration;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Administration
{
  public class IdentityControllerTest
  {
    private readonly HttpClient client;
    private readonly WebApplicationFactory<Program> application;
    private string refreshToken = "";

    public IdentityControllerTest()
    {
      application = TestApplication.Build();
      client = application.CreateClient();
      client.DefaultRequestHeaders.Add("App-Key", "abc");
      Authorize().GetAwaiter().GetResult();
    }

    [Theory]
    [InlineData("test", "", false, HttpStatusCode.BadRequest)]
    [InlineData("test@newuser.test", "123456789012", false, HttpStatusCode.Created)]
    [InlineData("test@newuser.test", "123456789012", true, HttpStatusCode.Unauthorized)]
    public async Task Test_CRUD_One_User(string userName, string password, bool unauthorized, HttpStatusCode resultCode)
    {
      // create
      if (unauthorized)
      {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "xyz");
      }

      var payload = $"{{\"name\": \"{userName}\",\"password\": \"{password}\"}}";
      var content = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v1.0/identity/user/create", content, TestContext.Current.CancellationToken);
      Assert.Equal(resultCode, result.StatusCode);
      if (result.IsSuccessStatusCode)
      {
        // read
        var createdUser = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var createdUserId = createdUser!.Id;
        result = await client.GetAsync($"/api/v1.0/identity/user/{createdUserId!}", TestContext.Current.CancellationToken);
        var userResult = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(result.IsSuccessStatusCode);
        Assert.Equal(createdUserId, userResult!.Id);

        // unique constraint
        result = await client.PostAsync("/api/v1.0/identity/user/create", content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);

        // update
        payload = $"{{\"name\": \"{userName}abc\",\"password\": null}}";
        var uContent = new StringContent(payload, Encoding.UTF8, "application/json");
        result = await client.PostAsync($"/api/v1.0/identity/user/{createdUserId}", uContent, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccessStatusCode);
        result = await client.GetAsync($"/api/v1.0/identity/user/{createdUserId}", TestContext.Current.CancellationToken);
        userResult = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(result.IsSuccessStatusCode);
        Assert.Equal($"{userName}abc", userResult!.Name);
        Assert.True(userResult.IsAdmin);

        //Delete
        result = await client.DeleteAsync($"/api/v1.0/identity/user/{createdUserId}", TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccessStatusCode);
        result = await client.GetAsync($"/api/v1.0/identity/user/{createdUserId}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        result = await client.DeleteAsync($"/api/v1.0/identity/user/{createdUserId}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);

        var serviceScope = application.Services.CreateScope();
        var userManager = serviceScope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<long>>>();
        var adminUser = await userManager.FindByIdAsync(1.ToString());
        await (userManager.RemoveFromRoleAsync(adminUser!, Identity.Application.IdentityConstants.Roles.Admin));
        await Authorize();
        result = await client.PostAsync("/api/v1.0/identity/user/create", content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
        await userManager.AddToRoleAsync(adminUser!, Identity.Application.IdentityConstants.Roles.Admin);
      }
    }

    [Fact]
    public async Task Test_DeleteList()
    {
      var serviceScope = application.Services.CreateScope();
      var userManager = serviceScope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<long>>>();
      var user1 = new IdentityUser<long> { Id = 42, UserName = "u1" };
      var user2 = new IdentityUser<long> { Id = 43, UserName = "u2" };
      var user3 = new IdentityUser<long> { Id = 44, UserName = "u3" };
      await userManager.CreateAsync(user1);
      await userManager.CreateAsync(user2);
      await userManager.CreateAsync(user3);

      var payload = $"[ 42,43,44]";
      var uContent = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync($"/api/v1.0/identity/user/deleteList", uContent, TestContext.Current.CancellationToken);
      Assert.True(result.IsSuccessStatusCode);

      Assert.False(userManager.Users.Any(u => u.Id == 42 || u.Id == 43 || u.Id == 44));
    }

    [Theory]
    [InlineData("test@user.test1", false, HttpStatusCode.OK)]
    [InlineData("test@user.test1", true, HttpStatusCode.Unauthorized)]
    public async Task Test_UpdateSettings(string newUsername, bool unauthorized, HttpStatusCode code)
    {
      if (unauthorized)
      {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "xyz");
      }

      var payload = $"{{\"name\": \"{newUsername}\"}}";
      var content = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v1.0/identity/user", content, TestContext.Current.CancellationToken);

      Assert.Equal(code, result.StatusCode);

      if (result.IsSuccessStatusCode)
      {
        result = await client.GetAsync("/api/v1.0/identity/connect/userinfo", TestContext.Current.CancellationToken);
        var userSettings = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(newUsername, userSettings!.Name);

        payload = $"{{\"name\": \"{TestApplication.UserName}\"}}";
        content = new StringContent(payload, Encoding.UTF8, "application/json");
        await client.PostAsync("/api/v1.0/identity/user", content, TestContext.Current.CancellationToken);
      }
    }

    [Theory]
    [InlineData("test@user.test", "secret123456", "pass0987654321", false, HttpStatusCode.OK)]
    [InlineData("test@user.test", "secret123456", "pass", false, HttpStatusCode.BadRequest)]
    [InlineData("test@user.test", "secret90876", "pass09876", false, HttpStatusCode.BadRequest)]
    [InlineData("test@user.test", "secret123456", "pass0987654321", true, HttpStatusCode.Unauthorized)]
    public async Task Test_UpdatePassword(string newUsername, string oldPassword, string newPassword, bool unauthorized, HttpStatusCode code)
    {
      if (unauthorized)
      {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "xyz");
      }

      var payload = $"{{\"name\": \"{newUsername}\", \"oldPassword\": \"{oldPassword}\", \"newPassword\": \"{newPassword}\"}}";
      var content = new StringContent(payload, Encoding.UTF8, "application/json");
      var result = await client.PostAsync("/api/v1.0/identity/user", content, TestContext.Current.CancellationToken);

      Assert.Equal(code, result.StatusCode);

      if (result.IsSuccessStatusCode)
      {
        payload = $"{{\"name\": \"{TestApplication.UserName}\", \"oldPassword\": \"pass0987654321\", \"newPassword\": \"{TestApplication.Password}\"}}";
        content = new StringContent(payload, Encoding.UTF8, "application/json");
        await client.PostAsync("/api/v1.0/identity/user", content, TestContext.Current.CancellationToken);
      }
    }

    [Fact]
    public async Task Test_RefreshTokens()
    {
      var newRefreshToken = refreshToken;
      var param = new KeyValuePair<string, string>("refresh_token", newRefreshToken);

      // send auth request
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "refresh_token"),
        new("client_id", "testClient"),
        new("scope", "offline_access"),
        param
      };

      // set tokens
      var tokenResponse = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      var result = await tokenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
      dynamic token = JObject.Parse(result);
      newRefreshToken = token.refresh_token;
      Assert.NotEqual(newRefreshToken, refreshToken);
      payload.Remove(param);
      payload.Add(new KeyValuePair<string, string>("refresh_token", newRefreshToken));
      var result2 = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.True(result2.IsSuccessStatusCode);
      await Task.Delay(10000, TestContext.Current.CancellationToken);
      result2 = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.False(result2.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Test_UserInfo()
    {
      var result = await client.GetAsync("/api/v1.0/identity/connect/userinfo", TestContext.Current.CancellationToken);
      result.EnsureSuccessStatusCode();
      var userSettings = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
      Assert.Equal(TestApplication.UserName, userSettings!.Name);
    }

    [Fact]
    public async Task Test_Logout()
    {
      var originalAuthorization = client.DefaultRequestHeaders.Authorization;

      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "xyz");

      var result = await client.PostAsync("/api/v1.0/identity/connect/logout", new FormUrlEncodedContent([]), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);

      client.DefaultRequestHeaders.Authorization = originalAuthorization;

      result = await client.PostAsync("/api/v1.0/identity/connect/logout", new FormUrlEncodedContent([]), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);

      result = await client.GetAsync("/api/v1.0/identity/connect/userinfo", TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
    }

    [Fact]
    public async Task Test_Logout_Ends_Only_Current_Session()
    {
      var (_, otherRefreshToken) = await Login(TestApplication.UserName, TestApplication.Password, "Other device");

      var result = await client.PostAsync("/api/v1.0/identity/connect/logout", new FormUrlEncodedContent([]), TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);

      Assert.False((await Refresh(refreshToken)).IsSuccessStatusCode);
      Assert.True((await Refresh(otherRefreshToken)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Test_Sessions_List_And_End()
    {
      var (_, otherRefreshToken) = await Login(TestApplication.UserName, TestApplication.Password, "Other device");

      var sessions = await ListSessions();
      Assert.Equal(2, sessions.Count);
      Assert.Single(sessions, session => session.IsCurrent);
      var other = Assert.Single(sessions, session => !session.IsCurrent);
      Assert.Equal("Other device", other.DeviceInfo);

      var result = await client.DeleteAsync($"/api/v1.0/identity/user/sessions/{other.Id}", TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);
      Assert.False((await Refresh(otherRefreshToken)).IsSuccessStatusCode);
      Assert.Single(await ListSessions(), session => session.IsCurrent);

      result = await client.DeleteAsync("/api/v1.0/identity/user/sessions/unknown", TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task Test_Sessions_Of_Other_User_Cannot_Be_Ended()
    {
      var content = new StringContent("{\"name\": \"test@other.test\",\"password\": \"123456789012\"}", Encoding.UTF8, "application/json");
      (await client.PostAsync("/api/v1.0/identity/user/create", content, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
      var (otherAccessToken, _) = await Login("test@other.test", "123456789012", "Other user");
      var ownSession = Assert.Single(await ListSessions());

      var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1.0/identity/user/sessions/{ownSession.Id}");
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherAccessToken);
      var result = await client.SendAsync(request, TestContext.Current.CancellationToken);

      Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
      Assert.Equal(ownSession.Id, Assert.Single(await ListSessions()).Id);
      Assert.True((await Refresh(refreshToken)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Test_Sessions_Revoke_All()
    {
      var (_, otherRefreshToken) = await Login(TestApplication.UserName, TestApplication.Password, "Other device");

      var result = await client.PostAsync("/api/v1.0/identity/user/sessions/revokeAll", null, TestContext.Current.CancellationToken);
      Assert.Equal(HttpStatusCode.OK, result.StatusCode);

      Assert.False((await Refresh(refreshToken)).IsSuccessStatusCode);
      Assert.False((await Refresh(otherRefreshToken)).IsSuccessStatusCode);
    }

    private async Task<List<Session>> ListSessions()
    {
      var result = await client.GetAsync("/api/v1.0/identity/user/sessions", TestContext.Current.CancellationToken);
      result.EnsureSuccessStatusCode();
      return JsonConvert.DeserializeObject<List<Session>>(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task<HttpResponseMessage> Refresh(string token)
    {
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "refresh_token"),
        new("client_id", "testClient"),
        new("refresh_token", token)
      };
      return await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
    }

    private async Task<(string AccessToken, string RefreshToken)> Login(string userName, string password, string? deviceInfo = null)
    {
      var payload = new List<KeyValuePair<string, string>>
      {
        new("grant_type", "password"),
        new("client_id", "testClient"),
        new("scope", "offline_access"),
        new("username", userName),
        new("password", password)
      };
      if (deviceInfo != null)
      {
        payload.Add(new("device_info", deviceInfo));
      }

      var result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), TestContext.Current.CancellationToken);
      Assert.True(result.IsSuccessStatusCode);
      dynamic token = JObject.Parse(await result.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
      return ((string)token.access_token, (string)token.refresh_token);
    }

    private async Task Authorize()
    {
      var (accessToken, refresh) = await Login(TestApplication.UserName, TestApplication.Password);
      refreshToken = refresh;
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    }
  }
}
