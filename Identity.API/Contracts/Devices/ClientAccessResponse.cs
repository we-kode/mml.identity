using System;
using System.Collections.Generic;

namespace Identity.Contracts.Devices;

/// <summary>
/// What a client may access.
/// </summary>
/// <param name="IsApproved">Whether an admin approved the client.</param>
/// <param name="IsConfirmed">Whether no code has to be confirmed anymore.</param>
/// <param name="Groups">Ids of the groups of the client, empty until it is approved.</param>
public record ClientAccessResponse(bool IsApproved, bool IsConfirmed, IList<Guid> Groups);
