using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Devices;
using System.Threading.Tasks;

namespace Identity.Application.Contracts.Devices;

/// <summary>
/// Stores the personal data of clients and their answers to the privacy consent.
/// </summary>
public interface IClientDataRepository
{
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
}
