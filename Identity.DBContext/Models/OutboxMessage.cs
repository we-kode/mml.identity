using System;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Identity.DBContext.Models
{
  /// <summary>
  /// An event that is stored together with a domain change and published to the message bus afterwards.
  /// </summary>
  public class OutboxMessage
  {
    /// <summary>
    /// Sequential id that defines the publishing order.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Full name of the event type.
    /// </summary>
    public string Type { get; set; } = null!;

    /// <summary>
    /// The event serialized as JSON.
    /// </summary>
    [Column(TypeName = "jsonb")]
    public string Payload { get; set; } = null!;

    /// <summary>
    /// UTC timestamp at which the message was queued.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Number of failed publishing attempts. A negative value marks a message that cannot be dispatched.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// The error of the last failed publishing attempt.
    /// </summary>
    public string? LastError { get; set; }

    /// <summary>
    /// Creates a new outbox message for the given event.
    /// </summary>
    /// <param name="event">The event to be published.</param>
    /// <returns>The outbox message containing the serialized event.</returns>
    public static OutboxMessage Create(object @event)
    {
      var type = @event.GetType();
      return new OutboxMessage
      {
        Type = type.FullName!,
        Payload = JsonSerializer.Serialize(@event, type),
        CreatedAt = DateTime.UtcNow,
      };
    }
  }
}
