using Identity.Application.Models.ClientGroups;
using System;
using System.Collections.Generic;

namespace Identity.Application.Models.Devices;

/// <summary>
/// Personal data, which the server stores about a client.
/// </summary>
/// <param name="ClientId">The id of the client.</param>
/// <param name="DisplayName">The name the client was registered with.</param>
/// <param name="DeviceIdentifier">The identification of the device.</param>
/// <param name="RegistrationDate">The time the client was registered.</param>
/// <param name="LastTokenRefreshDate">The last time the client requested a token.</param>
/// <param name="Groups">Names of the groups the client is assigned to.</param>
/// <param name="Consents">Answers of the client to the privacy consent, the latest first.</param>
public record ClientData(string ClientId, string DisplayName, string DeviceIdentifier, DateTime RegistrationDate, DateTime LastTokenRefreshDate, IList<string> Groups, IList<ClientConsentData> Consents);
