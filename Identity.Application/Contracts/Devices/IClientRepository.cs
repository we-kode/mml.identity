using Identity.Application.IdentityConstants;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Identity.Application.Contracts.Devices
{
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
    /// Returns List of api clients.
    /// </summary>
    /// <returns>List of client ids.</returns>
    IList<string> GetApiClients();

    /// <summary>
    /// Creates a new Client
    /// </summary>
    /// <param name="clientId">The client id</param>
    /// <param name="clientSecret">the client secret</param>
    /// <param name="b64PublicKey">base64 string of the public key</param>
    /// <param name="displayName">The name of the client which will be shown to admins.</param>
    /// <param name="deviceIdentifier">An identification of the device the client belongs to to differentiate between devices. E.g. the device name.</param>
    Task CreateClient(string clientId, string clientSecret, string b64PublicKey, string displayName, string deviceIdentifier);

    /// <summary>
    /// Updates one clients display name
    /// </summary>
    /// <param name="client">Client to be updated</param>
    /// <returns>True, if update successfull</returns>
    Task Update(Client client);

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
    void UpdateTokenRequestDate(string clientId);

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

    /// <summary>
    /// Loads the personal data stored about the client.
    /// </summary>
    /// <param name="clientId">Id of the client.</param>
    /// <returns>The data or null, if the client does not exist.</returns>
    ClientData? GetClientData(string clientId);

    /// <summary>
    /// Stores the answer of the client to the privacy consent, unless it equals the latest stored one. Only the latest
    /// <see cref="ConsentLimits.MaxEntries"/> answers are kept.
    /// </summary>
    /// <param name="clientId">Id of the client.</param>
    /// <param name="consent">The answer of the client.</param>
    /// <returns>False, if the client does not exist.</returns>
    Task<bool> SaveConsent(string clientId, ClientConsentData consent);

    /// <summary>
    /// Loads the statistics of the registered clients.
    /// </summary>
    /// <param name="from">First UTC day of the range.</param>
    /// <param name="to">Last UTC day of the range.</param>
    /// <param name="now">The current time.</param>
    ClientStatistics GetStatistics(DateOnly from, DateOnly to, DateTime now);
  }
}
