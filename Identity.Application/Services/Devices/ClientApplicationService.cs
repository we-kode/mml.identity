using Identity.Application.Contracts;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Administration;
using Identity.Application.Models.Devices;
using Identity.Application.Types.Administration;
using Identity.Application.Types.Devices;
using PasswordGenerator;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Identity.Application.Services.Devices;

/// <summary>
/// Creates and changes registered clients.
/// </summary>
public class ClientApplicationService(IClientRepository repository, ISettingRepository settings)
{
  private const int secretLength = 101;

  /// <summary>
  /// Generates new client
  /// </summary>
  /// <param name="b64PublicKey">the public key of the new client as base64 string</param>
  /// <param name="displayName">The name of the client which will be shown to admins.</param>
  /// <param name="deviceIdentifier">An identification of the device the client belongs to, to differentiate between devices. E.g. the device name.</param>
  /// <param name="showsCode">Whether the app of the device is able to show a code to be confirmed by an admin.</param>
  /// <returns><see cref="ApplicationClient"/></returns>
  public async Task<ApplicationClient?> CreateClient(string b64PublicKey, string displayName, string deviceIdentifier, bool showsCode = false)
  {
    var secret = new Password(secretLength).Next();
    var client = new ApplicationClient(Guid.NewGuid().ToString(), secret);
    if (repository.ClientExists(client.ClientId))
    {
      return null;
    }

    var confirmation = GetSettings().Confirmation;
    var code = confirmation == ClientConfirmation.Off ? null : RandomNumberGenerator.GetString("0123456789", ConfirmationLimits.CodeLength);
    await repository.CreateClient(client.ClientId, client.ClientSecret, b64PublicKey, displayName, deviceIdentifier, confirmation, code, showsCode).ConfigureAwait(false);
    return client;
  }

  /// <summary>
  /// Loads the global settings of the registration.
  /// </summary>
  /// <returns>The settings.</returns>
  public RegistrationSettings GetSettings() => new()
  {
    Confirmation = Enum.TryParse<ClientConfirmation>(settings.Get(SettingKeys.RegistrationConfirmation), out var confirmation) ? confirmation : ClientConfirmation.Off,
  };

  /// <summary>
  /// Stores the global settings of the registration. They apply to devices, which register afterwards.
  /// </summary>
  /// <param name="changed">The settings.</param>
  public Task SaveSettings(RegistrationSettings changed) => settings.Save(SettingKeys.RegistrationConfirmation, changed.Confirmation.ToString());

  /// <summary>
  /// Confirms, that a waiting device is the expected one. It is deleted after too many wrong codes.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="code">The code entered by the admin. Not needed, if the admin only compares it.</param>
  /// <param name="withoutCode">Whether the admin confirms a device, whose app is not able to show the code.</param>
  /// <returns>The result of the confirmation.</returns>
  public async Task<AdminChangeResult> Confirm(string clientId, string? code, bool withoutCode)
  {
    var approval = repository.GetApproval(clientId);
    if (approval == null)
    {
      return AdminChangeResult.NotFound;
    }

    if (approval.Confirmation == ClientConfirmation.Off)
    {
      return AdminChangeResult.Success;
    }

    if (!approval.ShowsCode ? !withoutCode : approval.Confirmation == ClientConfirmation.Enter && string.IsNullOrWhiteSpace(code))
    {
      return AdminChangeResult.ConfirmationRequired;
    }

    if (approval.ShowsCode && approval.Confirmation == ClientConfirmation.Enter && code!.Trim() != approval.Code)
    {
      if (await repository.CountWrongCode(clientId).ConfigureAwait(false) < ConfirmationLimits.MaxWrongCodes)
      {
        return AdminChangeResult.WrongCode;
      }

      await repository.DeleteClient(clientId).ConfigureAwait(false);
      return AdminChangeResult.ClientRejected;
    }

    await repository.Confirm(clientId).ConfigureAwait(false);
    return AdminChangeResult.Success;
  }

  /// <summary>
  /// Changes name, device and groups of a client. Admins, who may register devices, approve a waiting client with it.
  /// </summary>
  /// <param name="actor">Permissions of the admin who changes the client.</param>
  /// <param name="client">The client with its new values.</param>
  /// <returns>The result of the change.</returns>
  public async Task<AdminChangeResult> Update(AdminPermissions actor, Client client)
  {
    if (!repository.ClientExists(client.ClientId))
    {
      return AdminChangeResult.NotFound;
    }

    var current = repository.GetClient(client.ClientId);
    var changesClient = current.DisplayName != client.DisplayName || current.DeviceIdentifier != client.DeviceIdentifier;
    var changesGroups = !current.Groups.Select(g => g.Id).ToHashSet().SetEquals(client.Groups.Select(g => g.Id));
    if ((changesClient && !actor.HasAny(Permissions.Clients.Edit)) || (changesGroups && !actor.HasAny(Permissions.Clients.AssignGroups)))
    {
      return AdminChangeResult.Forbidden;
    }

    var approve = !current.IsApproved && actor.HasAny(Permissions.Clients.Register);
    if (approve && current.Confirmation != ClientConfirmation.Off)
    {
      return AdminChangeResult.ConfirmationRequired;
    }

    await repository.Update(client, approve).ConfigureAwait(false);
    return AdminChangeResult.Success;
  }
}
