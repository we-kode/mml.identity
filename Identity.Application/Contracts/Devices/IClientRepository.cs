using Identity.Application.IdentityConstants;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Types.Devices;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Identity.Application.Contracts.Devices;

/// <summary>
/// Stores the registered clients and the admin apps.
/// </summary>
public interface IClientRepository
{
  /// <summary>
  /// Loads list of clients.
  /// </summary>
  /// <param name="tagFilter">Tags on which the records will be filtered.</param>
  /// <param name="filter">Clients will be filtered by given string</param>
  /// <param name="skip">Elements to be skipped. default <see cref="List.Skip"/></param>
  /// <param name="filter">Elements to be loaded in one chunk. Default <see cref="List.Take"/></param>
  /// <returns><see cref="Clients"/></returns>
  Clients ListClients(TagFilter tagFilter, string? filter = null, int skip = List.Skip, int take = List.Take);

  /// <summary>
  /// Deletes one client and ends its online status.
  /// </summary>
  /// <param name="id">Id of client to be deleted</param>
  /// <param name="byClient">Whether the client removes its registration itself instead of an admin.</param>
  Task DeleteClient(string id, bool byClient = false);

  /// <summary>
  /// Lists the ids of the existing admin clients
  /// </summary>
  /// <returns><see cref="IList{T}"/> of client ids</returns>
  IList<Guid> ListAdminClientIds();

  /// <summary>
  /// Checks whether the given client is allowed to introspect the users access token.
  /// </summary>
  /// <param name="clientId">The id of the client.</param>
  /// <param name="clientSecret">The secret of the client.</param>
  /// <returns>True, if client is allowed to introspect access tokens.</returns>
  bool IsApiClient(string clientId, string clientSecret);

  /// <summary>
  /// Creates a new Client
  /// </summary>
  /// <param name="clientId">The client id</param>
  /// <param name="clientSecret">the client secret</param>
  /// <param name="b64PublicKey">base64 string of the public key</param>
  /// <param name="displayName">The name of the client which will be shown to admins.</param>
  /// <param name="deviceIdentifier">An identification of the device the client belongs to to differentiate between devices. E.g. the device name.</param>
  /// <param name="confirmation">How the code has to be confirmed before the approval.</param>
  /// <param name="code">The code shown on the device or null, if none is used.</param>
  /// <param name="showsCode">Whether the app of the device is able to show the code.</param>
  Task CreateClient(string clientId, string clientSecret, string b64PublicKey, string displayName, string deviceIdentifier,
    ClientConfirmation confirmation = ClientConfirmation.Off, string? code = null, bool showsCode = false);

  /// <summary>
  /// Loads the state of the approval of a client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <returns>The state or null, if the client does not exist.</returns>
  ClientApproval? GetApproval(string clientId);

  /// <summary>
  /// Stores, that the code of the client was confirmed.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  Task Confirm(string clientId);

  /// <summary>
  /// Counts a wrong code entered for the client.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <returns>Number of wrong codes entered so far.</returns>
  Task<int> CountWrongCode(string clientId);

  /// <summary>
  /// Updates one clients display name
  /// </summary>
  /// <param name="client">Client to be updated</param>
  /// <returns>True, if update successfull</returns>
  /// <param name="approve">Whether the client is approved with the update.</param>
  Task Update(Client client, bool approve = false);

  /// <summary>
  /// Determines if client exists
  /// </summary>
  /// <param name="clientId">id of the client</param>
  /// <returns>True, if client exists</returns>
  bool ClientExists(string clientId);

  /// <summary>
  /// Loads the saved base64 public key string of the client id
  /// </summary>
  /// <param name="clientId">Id of the client</param>
  /// <returns>Base64 string of the public key or null if no public key is stored for client.</returns>
  string? GetPublicKey(string clientId);

  /// <summary>
  /// Determines if one admin app client is created already
  /// </summary>
  /// <returns>True if admin app client exists.</returns>
  bool AdminAppExists();

  /// <summary>
  /// Creates admin app and returns the Client id
  /// </summary>
  /// <returns><see cref="Guid"/> of the client id.</returns>
  Task<Guid> CreateAdminApp();

  /// <summary>
  /// Returns a client by id.
  /// </summary>
  /// <param name="id">The id of the client.</param>
  /// <returns><see cref="Client"/></returns>
  Client GetClient(string id);

  /// <summary>
  /// Sets the token request date to current <see cref="DateTime.UtcNow"></see>
  /// </summary>
  /// <param name="clientId">The id of the client to be updated.</param>
  /// <param name="withNonce">Whether the client signed a nonce. From then on <see cref="RequiresNonce"/> is true for the client.</param>
  void UpdateTokenRequestDate(string clientId, bool withNonce = false);

  /// <summary>
  /// Determines if the client signed a nonce before, so token requests without one are refused.
  /// </summary>
  /// <param name="clientId">The id of the client.</param>
  /// <returns>True, if a nonce is required.</returns>
  bool RequiresNonce(string clientId);

  /// <summary>
  /// Assigns clients to groups.
  /// </summary>
  /// <param name="clients">Ids of clients.</param>
  /// <param name="initGroups">The ids of the init selected groups.</param>
  /// <param name="groups">Ids of groups.</param>
  void Assign(List<string> clients, List<Guid> initGroups, List<Guid> groups);

  /// <summary>
  /// Loads assinged groups of given clients.
  /// </summary>
  /// <param name="clients">Clients groups should be laoded.</param>
  /// <returns>Ids of assigned groups.</returns>
  Groups GetAssignedGroups(List<string> clients);
}
