using Identity.Application.IdentityConstants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using OpenIddict.Validation.AspNetCore;

namespace Identity.Sockets;

/// <summary>
/// SignalR hub, which sends <see cref="ClientStatusNotifier.EventName"/> to admins when a client comes online, goes offline or starts or stops listening.
/// </summary>
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
public class ClientStatusHub : Hub
{
}
