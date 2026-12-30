using Identity.Application.Services.Devices;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Identity.Sockets;

/// <summary>
/// Sends the changes of the online status to the admins connected to the <see cref="ClientStatusHub"/> and marks clients without heartbeat as offline every few seconds.
/// </summary>
public class ClientStatusNotifier(OnlineClients onlineClients, IHubContext<ClientStatusHub> hubContext) : BackgroundService
{
  /// <summary>
  /// Name of the event sent to the admins.
  /// </summary>
  public const string EventName = "CLIENT_STATUS_CHANGED";

  private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    onlineClients.Changed += Send;
    try
    {
      using var timer = new PeriodicTimer(Interval);
      while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
      {
        onlineClients.Expire(DateTime.UtcNow);
      }
    }
    catch (OperationCanceledException)
    {
      // The service stops.
    }
    finally
    {
      onlineClients.Changed -= Send;
    }
  }

  private void Send(string clientId, bool isOnline, bool isListening)
  {
    _ = hubContext.Clients.All.SendAsync(EventName, new { clientId, isOnline, isListening });
  }
}
