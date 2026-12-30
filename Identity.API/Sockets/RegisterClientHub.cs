using Identity.Application.IdentityConstants;
using Identity.Authorization;
using Microsoft.AspNetCore.SignalR;
using System;
using System.Threading.Tasks;

namespace Identity.Sockets
{
  /// <summary>
  /// Signalr hub to registrate new clients
  /// </summary>
  [RequirePermission(Permissions.Clients.Register)]
  public class RegisterClientHub(RegistrationTokens tokens) : Hub
  {
    public async Task SubscribeToClientRegistration()
    {
      await Groups.AddToGroupAsync(Context.ConnectionId, Context.ConnectionId).ConfigureAwait(false);
      _ = tokens.Run(Context.ConnectionId);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
      await tokens.Remove(Context.ConnectionId).ConfigureAwait(false);
      await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }
  }
}
