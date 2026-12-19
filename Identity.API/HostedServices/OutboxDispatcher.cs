using Identity.DBContext;
using Identity.DBContext.Models;
using Messages.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rebus.Bus;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Identity.HostedServices
{
  /// <summary>
  /// Publishes queued outbox messages to the message bus in the order they were stored.
  /// </summary>
  public class OutboxDispatcher(Func<ApplicationDBContext> contextFactory, IBus bus, ILogger<OutboxDispatcher> logger) : BackgroundService
  {
    /// <summary>
    /// Marker stored in <see cref="OutboxMessage.Attempts"/> for messages whose type cannot be dispatched.
    /// </summary>
    public const int UndispatchableMarker = -1;

    /// <summary>
    /// Maximum number of messages processed per dispatch run.
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// Duration after which messages that cannot be dispatched are removed.
    /// </summary>
    public static readonly TimeSpan UndispatchableRetention = TimeSpan.FromDays(30);

    private const int MaxErrorLength = 2000;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private static readonly Dictionary<string, Type> AllowedTypes = new[]
    {
      typeof(GroupCreated),
      typeof(GroupDeleted),
      typeof(GroupUpdated),
      typeof(ClientStateUpdated),
      typeof(AdminPermissionsChanged),
    }.ToDictionary(type => type.FullName!);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
      var nextCleanup = DateTime.MinValue;
      var failing = false;
      while (!stoppingToken.IsCancellationRequested)
      {
        try
        {
          if (DateTime.UtcNow >= nextCleanup)
          {
            await RemoveExpiredUndispatchable(contextFactory, DateTime.UtcNow - UndispatchableRetention, stoppingToken).ConfigureAwait(false);
            nextCleanup = DateTime.UtcNow + CleanupInterval;
          }

          await Dispatch(contextFactory, bus, logger, stoppingToken).ConfigureAwait(false);
          if (failing)
          {
            failing = false;
            logger.LogInformation("Dispatching outbox messages recovered.");
          }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
          return;
        }
        catch (Exception ex)
        {
          if (!failing)
          {
            failing = true;
            logger.LogWarning("Dispatching outbox messages failed, retrying until it succeeds: {Error}", ex.GetBaseException().Message);
          }
        }

        try
        {
          await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
          return;
        }
      }
    }

    /// <summary>
    /// Publishes the oldest pending outbox messages and removes them after successful publishing.
    /// Stops at the first failing message to preserve the order.
    /// </summary>
    /// <param name="contextFactory">Factory creating the database context.</param>
    /// <param name="bus">The message bus the events are published to.</param>
    /// <param name="logger">Logger for dispatching errors.</param>
    /// <param name="cancellationToken">Token to cancel the dispatching.</param>
    /// <returns>The number of published messages.</returns>
    public static async Task<int> Dispatch(Func<ApplicationDBContext> contextFactory, IBus bus, ILogger logger, CancellationToken cancellationToken = default)
    {
      using var context = contextFactory();
      var messages = await context.OutboxMessages
        .Where(message => message.Attempts != UndispatchableMarker)
        .OrderBy(message => message.Id)
        .Take(BatchSize)
        .ToListAsync(cancellationToken)
        .ConfigureAwait(false);

      var published = 0;
      foreach (var message in messages)
      {
        cancellationToken.ThrowIfCancellationRequested();
        var @event = Deserialize(message);
        if (@event == null)
        {
          logger.LogError("Outbox message {Id} of type '{Type}' cannot be dispatched and is skipped.", message.Id, message.Type);
          message.Attempts = UndispatchableMarker;
          message.LastError = $"Unknown message type '{message.Type}' or invalid payload.";
          await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
          continue;
        }

        try
        {
          await bus.Publish(@event).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
          if (message.Attempts == 0)
          {
            logger.LogWarning("Publishing outbox message {Id} failed, retrying until it succeeds: {Error}", message.Id, ex.GetBaseException().Message);
          }
          message.Attempts++;
          message.LastError = ex.Message.Length > MaxErrorLength ? ex.Message[..MaxErrorLength] : ex.Message;
          await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
          break;
        }

        if (message.Attempts > 0)
        {
          logger.LogInformation("Outbox message {Id} published after {Attempts} failed attempts.", message.Id, message.Attempts);
        }
        context.OutboxMessages.Remove(message);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        published++;
      }

      return published;
    }

    /// <summary>
    /// Removes messages that cannot be dispatched and were queued before the given point in time.
    /// </summary>
    /// <param name="contextFactory">Factory creating the database context.</param>
    /// <param name="queuedBefore">UTC point in time before which undispatchable messages are removed.</param>
    /// <param name="cancellationToken">Token to cancel the cleanup.</param>
    /// <returns>The number of removed messages.</returns>
    public static async Task<int> RemoveExpiredUndispatchable(Func<ApplicationDBContext> contextFactory, DateTime queuedBefore, CancellationToken cancellationToken = default)
    {
      using var context = contextFactory();
      var expired = await context.OutboxMessages
        .Where(message => message.Attempts == UndispatchableMarker && message.CreatedAt < queuedBefore)
        .ToListAsync(cancellationToken)
        .ConfigureAwait(false);
      context.OutboxMessages.RemoveRange(expired);
      await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
      return expired.Count;
    }

    private static object? Deserialize(OutboxMessage message)
    {
      if (!AllowedTypes.TryGetValue(message.Type, out var type))
      {
        return null;
      }

      try
      {
        return JsonSerializer.Deserialize(message.Payload, type);
      }
      catch (JsonException)
      {
        return null;
      }
    }
  }
}
