using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Models.Devices;
using Identity.Application.Types.Administration;
using PasswordGenerator;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Application.Services.Devices;

/// <summary>
/// Creates and changes registered clients.
/// </summary>
public class ClientApplicationService(IClientRepository repository)
{
  private const int secretLength = 101;

  /// <summary>
  /// Generates new client
  /// </summary>
  /// <param name="b64PublicKey">the public key of the new client as base64 string</param>
  /// <param name="displayName">The name of the client which will be shown to admins.</param>
  /// <param name="deviceIdentifier">An identification of the device the client belongs to, to differentiate between devices. E.g. the device name.</param>
  /// <returns><see cref="ApplicationClient"/></returns>
  public async Task<ApplicationClient?> CreateClient(string b64PublicKey, string displayName, string deviceIdentifier)
  {
    var secret = new Password(secretLength).Next();
    var client = new ApplicationClient(Guid.NewGuid().ToString(), secret);
    if (repository.ClientExists(client.ClientId))
    {
      return null;
    }
    await repository.CreateClient(client.ClientId, client.ClientSecret, b64PublicKey, displayName, deviceIdentifier).ConfigureAwait(false);
    return client;
  }

  /// <summary>
  /// Changes name, device and groups of a client.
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

    await repository.Update(client).ConfigureAwait(false);
    return AdminChangeResult.Success;
  }
}
