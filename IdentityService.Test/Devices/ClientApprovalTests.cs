using Identity.Application.Contracts;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Administration;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Application.Types.Administration;
using Identity.Application.Types.Devices;
using Identity.Controllers.Devices;
using Identity.DBContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test.Devices;

public sealed class ClientApprovalTests : IDisposable
{
  private static readonly AdminPermissions Registrar = new([Permissions.Clients.Register, Permissions.Clients.Edit, Permissions.Clients.AssignGroups], false);

  private readonly WebApplicationFactory<Program> application = TestApplication.Build();
  private readonly IServiceScope scope;
  private readonly ClientApplicationService service;
  private readonly IClientRepository repository;
  private readonly Guid group = Guid.NewGuid();

  public ClientApprovalTests()
  {
    scope = application.Services.CreateScope();
    service = scope.ServiceProvider.GetRequiredService<ClientApplicationService>();
    repository = scope.ServiceProvider.GetRequiredService<IClientRepository>();
    using var context = scope.ServiceProvider.GetRequiredService<Func<ApplicationDBContext>>()();
    context.Groups.Add(new() { Id = group, Name = "Default", IsDefault = true });
    context.SaveChanges();
  }

  public void Dispose()
  {
    scope.Dispose();
    application.Dispose();
  }

  private async Task<string> Register(ClientConfirmation confirmation = ClientConfirmation.Off, bool showsCode = true)
  {
    await service.SaveSettings(new RegistrationSettings { Confirmation = confirmation });
    return (await service.CreateClient("key", "Device", "Phone", showsCode))!.ClientId;
  }

  private Task<AdminChangeResult> Save(string id, AdminPermissions? actor = null) => service.Update(actor ?? Registrar, repository.GetClient(id));

  private Identity.Contracts.Devices.ClientAccessResponse Access(string id) => new ClientInfoController(repository).GetAccess(id).Value!;

  [Fact]
  public async Task NewClient_GetsNoGroupsUntilAnAdminSaves()
  {
    var id = await Register();
    var info = new ClientInfoController(repository);

    Assert.Empty(info.GetGroups(id).Value!);
    Assert.False(Access(id).IsApproved);
    Assert.Equal(group, Assert.Single(repository.GetClient(id).Groups).Id);
    Assert.Single(repository.ListClients(new TagFilter { Pending = true }).Items);

    // the unchanged save of older admin apps approves as well
    Assert.Equal(AdminChangeResult.Success, await Save(id));

    Assert.Equal([group], info.GetGroups(id).Value!);
    Assert.True(Access(id).IsApproved);
    Assert.Empty(repository.ListClients(new TagFilter { Pending = true }).Items);
  }

  [Fact]
  public async Task OnlyAdmins_WhoMayRegister_Approve()
  {
    var id = await Register();

    Assert.Equal(AdminChangeResult.Success, await Save(id, new([Permissions.Clients.Edit], false)));
    repository.Assign([id], [], [group]);

    Assert.False(Access(id).IsApproved);
  }

  [Fact]
  public void ExistingClients_AreApproved()
  {
    Assert.True(new Identity.DBContext.Models.OpenIddictClientApplication().Approved);
  }

  [Fact]
  public void UnknownClient_IsToldFromAMissingEndpoint()
  {
    var result = Assert.IsType<NotFoundObjectResult>(new ClientInfoController(repository).GetAccess("unknown").Result);
    Assert.Equal(ClientErrors.NotFound, result.Value);
  }

  [Fact]
  public async Task Compare_ShowsTheCodeToTheAdmin()
  {
    var id = await Register(ClientConfirmation.Compare);
    var code = repository.GetApproval(id)!.Code;

    Assert.Matches("^[0-9]{4}$", code);
    Assert.Equal(code, repository.GetClient(id).ConfirmationCode);
    Assert.Equal(AdminChangeResult.ConfirmationRequired, await Save(id));
    Assert.False(Access(id).IsConfirmed);

    Assert.Equal(AdminChangeResult.Success, await service.Confirm(id, null, false));
    Assert.True(Access(id).IsConfirmed);
    Assert.False(Access(id).IsApproved);
    Assert.Equal(AdminChangeResult.Success, await Save(id));
  }

  [Fact]
  public async Task Enter_NeedsTheCodeOfTheDevice()
  {
    var id = await Register(ClientConfirmation.Enter);
    var code = repository.GetApproval(id)!.Code!;

    Assert.Null(repository.GetClient(id).ConfirmationCode);
    Assert.Equal(AdminChangeResult.ConfirmationRequired, await service.Confirm(id, null, true));
    Assert.Equal(AdminChangeResult.WrongCode, await service.Confirm(id, code + "0", false));
    Assert.Equal(AdminChangeResult.Success, await service.Confirm(id, code, false));
    Assert.Equal(AdminChangeResult.Success, await Save(id));
  }

  [Fact]
  public async Task Enter_TooManyWrongCodes_DeleteTheClient()
  {
    var id = await Register(ClientConfirmation.Enter);
    for (var i = 1; i < ConfirmationLimits.MaxWrongCodes; i++)
    {
      Assert.Equal(AdminChangeResult.WrongCode, await service.Confirm(id, "wrong", false));
    }

    Assert.Equal(AdminChangeResult.ClientRejected, await service.Confirm(id, "wrong", false));
    Assert.False(repository.ClientExists(id));
  }

  [Theory]
  [InlineData(ClientConfirmation.Compare)]
  [InlineData(ClientConfirmation.Enter)]
  public async Task OldApp_IsConfirmedWithoutCodeOnlyExplicitly(ClientConfirmation confirmation)
  {
    var id = await Register(confirmation, showsCode: false);

    Assert.Null(repository.GetClient(id).ConfirmationCode);
    Assert.Equal(AdminChangeResult.ConfirmationRequired, await service.Confirm(id, null, false));
    Assert.Equal(AdminChangeResult.Success, await service.Confirm(id, null, true));
  }

  [Fact]
  public async Task Settings_ApplyToLaterRegistrations()
  {
    Assert.Equal(ClientConfirmation.Off, service.GetSettings().Confirmation);
    var id = await Register(ClientConfirmation.Compare);

    await service.SaveSettings(new RegistrationSettings());

    Assert.Equal(ClientConfirmation.Compare, repository.GetApproval(id)!.Confirmation);
    Assert.Equal("{\"Confirmation\":\"enter\"}", JsonSerializer.Serialize(new RegistrationSettings { Confirmation = ClientConfirmation.Enter }));
    Assert.Null(scope.ServiceProvider.GetRequiredService<ISettingRepository>().Get("unknown"));
  }
}
