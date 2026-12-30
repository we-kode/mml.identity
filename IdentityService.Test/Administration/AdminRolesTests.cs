using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Administration;
using Identity.Application.Types.Administration;
using Identity.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Administration;

public class AdminRolesTests
{
  private const string Password = "123456789012";
  private readonly WebApplicationFactory<Program> application;
  private readonly HttpClient superadmin;

  public AdminRolesTests()
  {
    application = TestApplication.Build();
    superadmin = LoginClient(TestApplication.UserName, TestApplication.Password).GetAwaiter().GetResult();
  }

  [Fact]
  public async Task Test_ExistingAdmin_BecomesSuperadmin()
  {
    var permissions = await Get<JObject>(superadmin, "/api/v1.0/identity/user/permissions");
    Assert.True((bool)permissions["isSuperadmin"]!);
    Assert.Equal([Permissions.FullAccess], permissions["permissions"]!.ToObject<string[]>());
  }

  [Fact]
  public async Task Test_RestrictedAdmin_CanOnlyUseGrantedPermissions()
  {
    var roleId = await CreateRole("Uploader", Permissions.Groups.View);
    var admin = await CreateAdmin("restricted@user.test", roleId);

    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1.0/identity/group", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync("/api/v1.0/identity/group", Json(new { name = "g1", isDefault = false }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1.0/identity/role/catalog", Ct)).StatusCode);

    // personal endpoints are available to every admin
    Assert.Single(await Get<JArray>(admin, "/api/v1.0/identity/user/sessions"));
    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1.0/identity/user/permissions", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await admin.PutAsync("/api/v1.0/identity/user/settings", Json(new { themeMode = "dark" }), Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_MultipleRoles_PermissionsAreCombined()
  {
    var viewRole = await CreateRole("Viewer", Permissions.Admins.View);
    var groupRole = await CreateRole("Group creator", Permissions.Groups.Create);
    var admin = await CreateAdmin("combined@user.test", viewRole, groupRole);

    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.Created, (await admin.PostAsync("/api/v1.0/identity/group", Json(new { name = "g2", isDefault = false }), Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_RevokedPermission_TakesEffectImmediately()
  {
    var roleId = await CreateRole("Admin viewer", Permissions.Admins.View);
    var admin = await CreateAdmin("revoked@user.test", roleId);
    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);

    // changing the role permissions
    var result = await superadmin.PostAsync($"/api/v1.0/identity/role/{roleId}", Json(new { name = "Admin viewer", permissions = new[] { Permissions.Groups.View } }), Ct);
    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);

    // removing the role from the admin
    await superadmin.PostAsync($"/api/v1.0/identity/role/{roleId}", Json(new { name = "Admin viewer", permissions = new[] { Permissions.Admins.View } }), Ct);
    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
    var adminId = await UserId("revoked@user.test");
    result = await superadmin.PostAsync($"/api/v1.0/identity/user/{adminId}", Json(new { name = "revoked@user.test", roles = new long[0] }), Ct);
    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_DeletedAdmin_LosesAccessImmediately()
  {
    var roleId = await CreateRole("Admin viewer", Permissions.Admins.View);
    var admin = await CreateAdmin("deleted@user.test", roleId);
    var adminId = await UserId("deleted@user.test");

    Assert.Equal(HttpStatusCode.OK, (await superadmin.DeleteAsync($"/api/v1.0/identity/user/{adminId}", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/v1.0/identity/user/list", Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_AssignRoles_RequiresPermission()
  {
    var editRole = await CreateRole("Editor", Permissions.Admins.Edit, Permissions.Admins.Create);
    var otherRole = await CreateRole("Other", Permissions.Groups.View);
    var admin = await CreateAdmin("editor@user.test", editRole);

    var result = await admin.PostAsync("/api/v1.0/identity/user/create", Json(new { name = "new@user.test", password = Password, roles = new[] { otherRole } }), Ct);
    Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
    result = await admin.PostAsync("/api/v1.0/identity/user/create", Json(new { name = "new@user.test", password = Password }), Ct);
    Assert.Equal(HttpStatusCode.Created, result.StatusCode);
    var newId = JsonConvert.DeserializeObject<User>(await result.Content.ReadAsStringAsync(Ct))!.Id;
    result = await admin.PostAsync($"/api/v1.0/identity/user/{newId}", Json(new { name = "new@user.test", roles = new[] { otherRole } }), Ct);
    Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
  }

  [Fact]
  public async Task Test_SuperadminRules()
  {
    var superadminRole = await SuperadminRoleId();
    var assignRole = await CreateRole("Role assigner", Permissions.Admins.AssignRoles, Permissions.Admins.Delete, Permissions.Admins.Edit);
    var admin = await CreateAdmin("assigner@user.test", assignRole);
    var other = await CreateAdmin("other@user.test");
    var assignerId = await UserId("assigner@user.test");
    var otherId = await UserId("other@user.test");
    var superadminId = await UserId(TestApplication.UserName);

    // only superadmins assign the superadmin role
    var result = await admin.PostAsync($"/api/v1.0/identity/user/{otherId}", Json(new { name = "other@user.test", roles = new[] { superadminRole } }), Ct);
    Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
    Assert.Equal("SUPERADMIN_REQUIRED", await result.Content.ReadAsStringAsync(Ct));

    // own roles cannot be changed
    result = await admin.PostAsync($"/api/v1.0/identity/user/{assignerId}", Json(new { name = "assigner@user.test", roles = new long[0] }), Ct);
    Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
    Assert.Equal("OWN_ROLES", await result.Content.ReadAsStringAsync(Ct));

    // only superadmins delete or change superadmins
    result = await admin.DeleteAsync($"/api/v1.0/identity/user/{superadminId}", Ct);
    Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
    result = await admin.PostAsync($"/api/v1.0/identity/user/{superadminId}", Json(new { name = "changed@user.test" }), Ct);
    Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);

    // own account cannot be deleted
    result = await superadmin.DeleteAsync($"/api/v1.0/identity/user/{superadminId}", Ct);
    Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
    Assert.Equal("SELF_DELETE", await result.Content.ReadAsStringAsync(Ct));

    // superadmins can promote and delete other superadmins
    result = await superadmin.PostAsync($"/api/v1.0/identity/user/{otherId}", Json(new { name = "other@user.test", roles = new[] { superadminRole } }), Ct);
    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    Assert.True((await Get<JObject>(other, "/api/v1.0/identity/user/permissions"))["isSuperadmin"]!.Value<bool>());
    result = await superadmin.DeleteAsync($"/api/v1.0/identity/user/{otherId}", Ct);
    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
  }

  [Fact]
  public async Task Test_FullAccess_IsOnlyGrantedBySuperadmins()
  {
    var managerRole = await CreateRole("Manager", Permissions.RoleManagement.Create, Permissions.RoleManagement.Edit, Permissions.RoleManagement.Delete,
      Permissions.Admins.AssignRoles, Permissions.Admins.Edit, Permissions.Admins.Delete, Permissions.Admins.ResetPassword);
    var fullRole = await CreateRole("Full", Permissions.FullAccess);
    var otherRole = await CreateRole("Viewer", Permissions.Records.View);
    var manager = await CreateAdmin("manager@user.test", managerRole);
    await CreateAdmin("full@user.test", fullRole);
    await CreateAdmin("other@user.test");
    var fullId = await UserId("full@user.test");
    var otherId = await UserId("other@user.test");
    var full = new { name = "Any", permissions = new[] { Permissions.FullAccess } };
    var view = new { name = "Any", permissions = new[] { Permissions.Records.View } };
    async Task Rejected(HttpStatusCode status, string code, string url, object body)
    {
      var result = await manager.PostAsync($"/api/v1.0/identity/{url}", Json(body), Ct);
      Assert.Equal((status, code), (result.StatusCode, await result.Content.ReadAsStringAsync(Ct)));
    }

    // roles with full access and the own role
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", "role", full);
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", $"role/{otherRole}", full);
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", $"role/{fullRole}", view);
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", "role/deleteList", new[] { fullRole });
    await Rejected(HttpStatusCode.Conflict, "OWN_ROLES", $"role/{managerRole}", view);
    await Rejected(HttpStatusCode.Conflict, "OWN_ROLES", "role/deleteList", new[] { managerRole });

    // admins with full access
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", $"user/{otherId}", new { name = "other@user.test", roles = new[] { fullRole } });
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", $"user/{fullId}", new { name = "full@user.test", password = Password });
    await Rejected(HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED", "user/deleteList", new[] { fullId });

    Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/v1.0/identity/role/{otherRole}", Json(view), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await superadmin.PostAsync($"/api/v1.0/identity/role/{fullRole}", Json(new { name = "Full", view.permissions }), Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_OnlyOwnPermissions_AreGranted()
  {
    var helper = await CreateAdmin("helper@user.test", await CreateRole("Helper", Permissions.Admins.Create, Permissions.Admins.AssignRoles, Permissions.Admins.Edit,
      Permissions.RoleManagement.Create, Permissions.RoleManagement.Edit, Permissions.Groups.View));
    var power = await CreateRole("Power", Permissions.Records.Delete);
    var viewer = await CreateRole("Group viewer", Permissions.Groups.View);
    await CreateAdmin("powerful@user.test", power);
    var powerfulId = await UserId("powerful@user.test");
    async Task Expect(HttpStatusCode status, string url, object body)
    {
      var result = await helper.PostAsync($"/api/v1.0/identity/{url}", Json(body), Ct);
      Assert.Equal(status, result.StatusCode);
      if (status == HttpStatusCode.Forbidden)
      {
        Assert.Equal("MISSING_PERMISSIONS", await result.Content.ReadAsStringAsync(Ct));
      }
    }

    await Expect(HttpStatusCode.Forbidden, "user/create", new { name = "puppet@user.test", password = Password, roles = new[] { power } });
    await Expect(HttpStatusCode.Forbidden, "role", new { name = "New", permissions = new[] { Permissions.Records.Delete } });
    await Expect(HttpStatusCode.Forbidden, $"role/{viewer}", new { name = "Group viewer", permissions = new[] { Permissions.Groups.View, Permissions.Records.Delete } });

    // own permissions can be granted and existing ones of others stay
    await Expect(HttpStatusCode.Created, "user/create", new { name = "viewer@user.test", password = Password, roles = new[] { viewer } });
    await Expect(HttpStatusCode.OK, $"user/{powerfulId}", new { name = "powerful@user.test", roles = new[] { power, viewer } });
    await Expect(HttpStatusCode.OK, $"role/{power}", new { name = "Renamed", permissions = new[] { Permissions.Records.View, Permissions.Records.Delete } });
  }

  [Fact]
  public async Task Test_CreateAdmin_ReportsAllInvalidFields()
  {
    var result = await superadmin.PostAsync("/api/v1.0/identity/user/create", Json(new { name = TestApplication.UserName }), Ct);

    Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    var errors = (JObject)JObject.Parse(await result.Content.ReadAsStringAsync(Ct))["errors"]!;
    Assert.Equal(["Name", "Password"], errors.Properties().Select(p => p.Name).Order());
  }

  [Fact]
  public async Task Test_CreateAdmin_WithUnknownRole_KeepsNoAccount()
  {
    var result = await superadmin.PostAsync("/api/v1.0/identity/user/create", Json(new { name = "unknown-role@user.test", password = Password, roles = new[] { 4711 } }), Ct);

    Assert.Equal((HttpStatusCode.BadRequest, "INVALID_ROLE"), (result.StatusCode, await result.Content.ReadAsStringAsync(Ct)));
    using var scope = application.Services.CreateScope();
    Assert.False(await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().UserExists("unknown-role@user.test"));
  }

  [Fact]
  public async Task Test_UpdateAdmin_ChecksPermissionsBeforeTheName()
  {
    var admin = await CreateAdmin("name-editor@user.test", await CreateRole("Editor", Permissions.Admins.Edit));
    await CreateAdmin("renamed@user.test");
    var id = await UserId("renamed@user.test");
    var superadminId = await UserId(TestApplication.UserName);

    var taken = await admin.PostAsync($"/api/v1.0/identity/user/{id}", Json(new { name = "name-editor@user.test" }), Ct);
    Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
    Assert.NotNull(JObject.Parse(await taken.Content.ReadAsStringAsync(Ct))["errors"]!["Name"]);

    var forbidden = await admin.PostAsync($"/api/v1.0/identity/user/{superadminId}", Json(new { name = "name-editor@user.test" }), Ct);
    Assert.Equal((HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED"), (forbidden.StatusCode, await forbidden.Content.ReadAsStringAsync(Ct)));
    Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1.0/identity/user/{id}", Json(new { name = "free@user.test" }), Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_List_MarksDeletableAdmins()
  {
    var admin = await CreateAdmin("remover@user.test", await CreateRole("Remover", Permissions.Admins.Delete));
    await CreateAdmin("plain@user.test");

    async Task<Dictionary<string, bool>> Deletable(HttpClient client) =>
      (await Get<JObject>(client, "/api/v1.0/identity/user/list"))["items"]!.ToDictionary(u => u["name"]!.Value<string>()!, u => u["isDeletable"]!.Value<bool>());

    Assert.Equal(
      new Dictionary<string, bool> { ["remover@user.test"] = false, ["plain@user.test"] = true, [TestApplication.UserName] = false },
      await Deletable(admin));
    Assert.Equal(
      new Dictionary<string, bool> { ["remover@user.test"] = true, ["plain@user.test"] = true, [TestApplication.UserName] = false },
      await Deletable(superadmin));
  }

  [Fact]
  public async Task Test_UpdateClient_RequiresThePermissionForEachChange()
  {
    var editor = await CreateAdmin("client-editor@user.test", await CreateRole("Client editor", Permissions.Clients.Edit));
    var assigner = await CreateAdmin("client-assigner@user.test", await CreateRole("Client assigner", Permissions.Clients.AssignGroups));
    var clientId = System.Guid.NewGuid();
    using var scope = application.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<Identity.Application.Contracts.Devices.IClientRepository>().CreateClient(clientId.ToString(), "secret", "key", "Phone", "phone");
    var group = await scope.ServiceProvider.GetRequiredService<Identity.Application.Contracts.ClientGroups.IGroupRepository>().CreateNewGroup("Family", false);

    async Task<HttpStatusCode> Save(HttpClient client, string displayName, params object[] groups) =>
      (await client.PostAsync("/api/v1.0/identity/client", Json(new { clientId, displayName, deviceIdentifier = "phone", groups }), Ct)).StatusCode;

    Assert.Equal(HttpStatusCode.Forbidden, await Save(assigner, "Renamed"));
    Assert.Equal(HttpStatusCode.Forbidden, await Save(editor, "Phone", group));
    Assert.Equal(HttpStatusCode.OK, await Save(assigner, "Phone", group));
    Assert.Equal(HttpStatusCode.OK, await Save(editor, "Renamed", group));
  }

  [Fact]
  public async Task Test_ResetPassword_ReplacesThePasswordOnce()
  {
    var manager = await CreateAdmin("resetter@user.test", await CreateRole("Resetter", Permissions.Admins.ResetPassword, Permissions.Groups.View));
    await CreateAdmin("forgetful@user.test", await CreateRole("Groups", Permissions.Groups.View));
    var id = await UserId("forgetful@user.test");
    Assert.True((await Get<JObject>(manager, $"/api/v1.0/identity/user/{id}"))["canResetPassword"]!.Value<bool>());

    var result = await manager.PostAsync($"/api/v1.0/identity/user/{id}/resetPassword", null, Ct);

    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    Assert.True(result.Headers.CacheControl!.NoStore);
    var password = JObject.Parse(await result.Content.ReadAsStringAsync(Ct))["password"]!.Value<string>()!;
    Assert.Equal(16, password.Length);
    using var scope = application.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
    Assert.False(await users.Validate("forgetful@user.test", Password));
    Assert.True(await users.Validate("forgetful@user.test", password));
    Assert.False(await users.IsActive(id));
    Assert.Single(await Get<JArray>(await LoginClient("forgetful@user.test", password), "/api/v1.0/identity/user/sessions"));
  }

  [Fact]
  public async Task Test_OneTimePassword_HasToBeChangedFirst()
  {
    const string list = "/api/v1.0/identity/user/list";
    const string own = "/api/v1.0/identity/user";
    const string name = "one-time@user.test";
    async Task<HttpStatusCode> ChangePassword(HttpClient client, string oldPassword, string newPassword) =>
      (await client.PostAsync(own, Json(new { name, oldPassword, newPassword }), Ct)).StatusCode;
    async Task CheckLocked(HttpClient client)
    {
      Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(list, Ct)).StatusCode);
      Assert.Empty((await Get<JObject>(client, $"{own}/permissions"))["permissions"]!);
      Assert.False((await Get<JObject>(client, "/api/v1.0/identity/connect/userinfo"))["isConfirmed"]!.Value<bool>());
    }

    // initial password of a new admin
    var created = await superadmin.PostAsync($"{own}/create", Json(new { name, password = Password, roles = new[] { await SuperadminRoleId() } }), Ct);
    Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    var admin = await LoginClient(name, Password);
    await CheckLocked(admin);
    Assert.Equal(HttpStatusCode.BadRequest, await ChangePassword(admin, Password, Password));
    await CheckLocked(admin);
    Assert.Equal(HttpStatusCode.OK, await ChangePassword(admin, Password, "an-own-password"));
    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(list, Ct)).StatusCode);

    // the reset also locks access tokens issued before
    var reset = await superadmin.PostAsync($"{own}/{await UserId(name)}/resetPassword", null, Ct);
    var oneTime = JObject.Parse(await reset.Content.ReadAsStringAsync(Ct))["password"]!.Value<string>()!;
    Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync(list, Ct)).StatusCode);
    admin = await LoginClient(name, oneTime);
    await CheckLocked(admin);
    Assert.Equal(HttpStatusCode.BadRequest, await ChangePassword(admin, oneTime, oneTime));
    Assert.Equal(HttpStatusCode.OK, await ChangePassword(admin, oneTime, "another-own-password"));
    Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(list, Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_ResetPassword_GrantsNoFurtherPermissions()
  {
    var editor = await CreateAdmin("only-editor@user.test", await CreateRole("Only editor", Permissions.Admins.Edit));
    var manager = await CreateAdmin("password-manager@user.test", await CreateRole("Password manager", Permissions.Admins.Edit, Permissions.Admins.ResetPassword));
    await CreateAdmin("plain-target@user.test");
    await CreateAdmin("strong-target@user.test", await CreateRole("Role editor", Permissions.RoleManagement.Edit));
    await CreateAdmin("full-target@user.test", await CreateRole("Full", Permissions.FullAccess));

    // the own endpoint and a new password of older admin apps follow the same rules
    async Task Check(HttpClient client, string target, HttpStatusCode status, string code)
    {
      var id = await UserId(target);
      var allowed = status == HttpStatusCode.OK;
      Assert.Equal(allowed, (await Get<JObject>(client, $"/api/v1.0/identity/user/{id}"))["canResetPassword"]!.Value<bool>());
      var update = await client.PostAsync($"/api/v1.0/identity/user/{id}", Json(new { name = target, password = "changed-by-other" }), Ct);
      Assert.Equal((status, code), (update.StatusCode, await update.Content.ReadAsStringAsync(Ct)));
      var reset = await client.PostAsync($"/api/v1.0/identity/user/{id}/resetPassword", null, Ct);
      Assert.Equal(status, reset.StatusCode);
      if (!allowed)
      {
        Assert.Equal(code, await reset.Content.ReadAsStringAsync(Ct));
        using var scope = application.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().Validate(target, "changed-by-other"));
      }
    }

    await Check(editor, "plain-target@user.test", HttpStatusCode.Forbidden, "");
    await Check(manager, "strong-target@user.test", HttpStatusCode.Forbidden, "MORE_PERMISSIONS");
    await Check(manager, "full-target@user.test", HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED");
    await Check(manager, TestApplication.UserName, HttpStatusCode.Forbidden, "SUPERADMIN_REQUIRED");
    await Check(manager, "password-manager@user.test", HttpStatusCode.Conflict, "OWN_PASSWORD");
    await Check(superadmin, TestApplication.UserName, HttpStatusCode.Conflict, "OWN_PASSWORD");
    await Check(manager, "plain-target@user.test", HttpStatusCode.OK, "");
    await Check(superadmin, "strong-target@user.test", HttpStatusCode.OK, "");
    // the permissions count, although they are withheld until the password is changed
    await Check(manager, "strong-target@user.test", HttpStatusCode.Forbidden, "MORE_PERMISSIONS");
    await Check(superadmin, "full-target@user.test", HttpStatusCode.OK, "");
  }

  [Fact]
  public async Task Test_LastSuperadmin_CannotBeRemoved()
  {
    using var scope = application.Services.CreateScope();
    var service = scope.ServiceProvider.GetRequiredService<AdminRoleService>();
    var roles = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
    var superadminId = await UserId(TestApplication.UserName);
    var actor = new AdminPermissions([Permissions.FullAccess], true);

    Assert.Equal(1, await roles.CountSuperadmins());
    Assert.Equal(AdminChangeResult.LastSuperadmin, await scope.ServiceProvider.GetRequiredService<AdminAccountService>().Delete(superadminId + 1000, actor, [superadminId]));
    Assert.Equal(AdminChangeResult.LastSuperadmin, await service.SetUserRoles(superadminId + 1000, actor, superadminId, []));
  }

  [Fact]
  public async Task Test_SuperadminRole_IsProtected()
  {
    var id = await SuperadminRoleId();
    var result = await superadmin.PostAsync($"/api/v1.0/identity/role/{id}", Json(new { name = "Renamed", permissions = new[] { Permissions.Groups.View } }), Ct);
    Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
    Assert.Equal("ROLE_PROTECTED", await result.Content.ReadAsStringAsync(Ct));

    await superadmin.PostAsync("/api/v1.0/identity/role/deleteList", Json(new[] { id }), Ct);
    Assert.Equal(HttpStatusCode.OK, (await superadmin.GetAsync($"/api/v1.0/identity/role/{id}", Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_Role_CRUD_And_Validation()
  {
    var catalog = (await Get<JArray>(superadmin, "/api/v1.0/identity/role/catalog")).Select(p => p["key"]!.Value<string>()!).ToArray();
    Assert.Contains(Permissions.Records.Upload, catalog);
    Assert.Equal(catalog.Length, catalog.Distinct().Count());

    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PostAsync("/api/v1.0/identity/role", Json(new { name = "Invalid", permissions = new[] { "unknown" } }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PostAsync("/api/v1.0/identity/role", Json(new { name = Roles.Admin, permissions = new string[0] }), Ct)).StatusCode);

    var id = await CreateRole("Full", Permissions.FullAccess, Permissions.Groups.View);
    var role = await Get<JObject>(superadmin, $"/api/v1.0/identity/role/{id}");
    Assert.True(role["isFullAccess"]!.Value<bool>());
    Assert.Equal([Permissions.FullAccess], role["permissions"]!.ToObject<string[]>());
    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PostAsync("/api/v1.0/identity/role", Json(new { name = "full", permissions = new string[0] }), Ct)).StatusCode);

    var list = await Get<JObject>(superadmin, "/api/v1.0/identity/role?take=-1");
    Assert.Equal(Roles.Superadmin, list["items"]![0]!["name"]!.Value<string>());
    Assert.DoesNotContain(list["items"]!, r => r["name"]!.Value<string>() == Roles.Admin);

    Assert.Equal(HttpStatusCode.OK, (await superadmin.PostAsync("/api/v1.0/identity/role/deleteList", Json(new[] { id }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.NotFound, (await superadmin.GetAsync($"/api/v1.0/identity/role/{id}", Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_Role_GrantsRequiredPermissions()
  {
    var id = await CreateRole("Editor", Permissions.Records.Edit, Permissions.Transcripts.Export);
    var role = await Get<JObject>(superadmin, $"/api/v1.0/identity/role/{id}");
    Assert.Equal(
      new[] { Permissions.Records.Edit, Permissions.Records.View, Permissions.Transcripts.Export, Permissions.Transcripts.View }.Order(),
      role["permissions"]!.ToObject<string[]>()!.Order());
  }

  [Theory]
  [InlineData(Permissions.Records.View)]
  [InlineData(Permissions.Settings.Ai)]
  [InlineData(Permissions.Groups.Delete, Permissions.Groups.View)]
  [InlineData(Permissions.Covers.Create, Permissions.Covers.View)]
  [InlineData(Permissions.Genres.Create, Permissions.Genres.View)]
  [InlineData(Permissions.Share.Create, Permissions.Records.View)]
  [InlineData(Permissions.Records.Backup, Permissions.Records.View)]
  [InlineData(Permissions.Settings.Backup)]
  [InlineData(Permissions.Clients.Statistics, Permissions.Statistics.View)]
  [InlineData(Permissions.Clients.Register, Permissions.Clients.View, Permissions.Clients.Edit, Permissions.Clients.AssignGroups, Permissions.Clients.Delete)]
  [InlineData(Permissions.FederationRules.Edit, Permissions.FederationRules.View, Permissions.FederationPeers.View)]
  public void Test_Requirements(string permission, params string[] required)
  {
    Assert.Equal(required.Order(), Permissions.Requirements(permission).Order());
  }

  [Fact]
  public async Task Test_Settings()
  {
    Assert.Equal(HttpStatusCode.NoContent, (await superadmin.GetAsync("/api/v1.0/identity/user/settings", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.OK, (await superadmin.PutAsync("/api/v1.0/identity/user/settings", Json(new { themeMode = "dark", cacheDuration = 7, isFolderView = true }), Ct)).StatusCode);
    var settings = await Get<JObject>(superadmin, "/api/v1.0/identity/user/settings");
    Assert.Equal("dark", settings["themeMode"]!.Value<string>());
    Assert.Equal(7, settings["cacheDuration"]!.Value<int>());

    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PutAsync("/api/v1.0/identity/user/settings", Json(new { nested = new { a = 1 } }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PutAsync("/api/v1.0/identity/user/settings", Json(new[] { 1 }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PutAsync("/api/v1.0/identity/user/settings", Json(new { big = new string('x', 17 * 1024) }), Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.BadRequest, (await superadmin.PutAsync("/api/v1.0/identity/user/settings", new StringContent("{\"in valid\":1}", Encoding.UTF8, "application/json"), Ct)).StatusCode);

    Assert.Equal(HttpStatusCode.OK, (await superadmin.DeleteAsync("/api/v1.0/identity/user/settings", Ct)).StatusCode);
    Assert.Equal(HttpStatusCode.NoContent, (await superadmin.GetAsync("/api/v1.0/identity/user/settings", Ct)).StatusCode);
  }

  [Fact]
  public async Task Test_Settings_AreDeletedWithAdmin()
  {
    var admin = await CreateAdmin("settings@user.test");
    await admin.PutAsync("/api/v1.0/identity/user/settings", Json(new { language = "de" }), Ct);
    var adminId = await UserId("settings@user.test");
    await superadmin.DeleteAsync($"/api/v1.0/identity/user/{adminId}", Ct);

    using var scope = application.Services.CreateScope();
    Assert.Null(await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().GetSettings(adminId));
  }

  [Fact]
  public async Task Test_InternalPermissions_RequireInternalScope()
  {
    Assert.Equal(HttpStatusCode.Forbidden, (await superadmin.GetAsync("/api/v1.0/identity/internal/admininfo/1/permissions", Ct)).StatusCode);
  }

  [Fact]
  public void Test_EveryAdminEndpoint_RequiresPermission()
  {
    // Endpoints every admin may use, because they only concern the own account or lookup data.
    var anyAdmin = new HashSet<string>
    {
      "IdentityController.Post", "IdentityController.Sessions", "IdentityController.DeleteSession", "IdentityController.RevokeAllSessions",
      "IdentityController.GetPermissions", "IdentityController.Settings", "IdentityController.SaveSettings", "IdentityController.DeleteSettings",
      "AuthenticationController.UserInfo", "AuthenticationController.Logout", "GroupController.List",
    };

    var assembly = typeof(Program).Assembly;
    var missing = new List<string>();
    foreach (var type in assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) || typeof(Hub).IsAssignableFrom(t)))
    {
      var classAdmin = IsAdmin(type);
      if (typeof(Hub).IsAssignableFrom(type))
      {
        if (classAdmin && type.GetCustomAttribute<RequirePermissionAttribute>() == null)
        {
          missing.Add(type.Name);
        }
        continue;
      }

      foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
      {
        if ((classAdmin || IsAdmin(method))
          && method.GetCustomAttribute<RequirePermissionAttribute>() == null
          && type.GetCustomAttribute<RequirePermissionAttribute>() == null
          && !anyAdmin.Contains($"{type.Name}.{method.Name}"))
        {
          missing.Add($"{type.Name}.{method.Name}");
        }
      }
    }

    Assert.Empty(missing);
  }

  private static bool IsAdmin(MemberInfo member) => member.GetCustomAttributes<AuthorizeAttribute>().Any(a => a.Policy == Roles.Admin && a is not RequirePermissionAttribute);

  private static System.Threading.CancellationToken Ct => TestContext.Current.CancellationToken;

  private static StringContent Json(object value) => new(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json");

  private static async Task<T> Get<T>(HttpClient client, string url)
  {
    var result = await client.GetAsync(url, Ct);
    Assert.True(result.IsSuccessStatusCode, $"{url}: {result.StatusCode}");
    return JsonConvert.DeserializeObject<T>(await result.Content.ReadAsStringAsync(Ct))!;
  }

  private async Task<long> CreateRole(string name, params string[] permissions)
  {
    var result = await superadmin.PostAsync("/api/v1.0/identity/role", Json(new { name, permissions }), Ct);
    Assert.Equal(HttpStatusCode.Created, result.StatusCode);
    return JObject.Parse(await result.Content.ReadAsStringAsync(Ct))["id"]!.Value<long>();
  }

  private async Task<HttpClient> CreateAdmin(string name, params long[] roles)
  {
    var result = await superadmin.PostAsync("/api/v1.0/identity/user/create", Json(new { name, password = Password, roles }), Ct);
    Assert.Equal(HttpStatusCode.Created, result.StatusCode);
    using var scope = application.Services.CreateScope();
    Assert.True(await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().UpdateUserPassword(await UserId(name), Password, Password));
    return await LoginClient(name, Password);
  }

  private async Task<long> UserId(string name)
  {
    using var scope = application.Services.CreateScope();
    return (await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().GetUser(name)).Id;
  }

  private async Task<long> SuperadminRoleId()
  {
    using var scope = application.Services.CreateScope();
    return await scope.ServiceProvider.GetRequiredService<IRoleRepository>().GetSuperadminRoleId();
  }

  private async Task<HttpClient> LoginClient(string userName, string password)
  {
    var client = application.CreateClient();
    client.DefaultRequestHeaders.Add("App-Key", "abc");
    var payload = new List<KeyValuePair<string, string>>
    {
      new("grant_type", "password"),
      new("client_id", "testClient"),
      new("scope", "offline_access"),
      new("username", userName),
      new("password", password)
    };
    var result = await client.PostAsync("/api/v1.0/identity/connect/token", new FormUrlEncodedContent(payload), Ct);
    Assert.True(result.IsSuccessStatusCode);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string)JObject.Parse(await result.Content.ReadAsStringAsync(Ct))["access_token"]!);
    return client;
  }
}
