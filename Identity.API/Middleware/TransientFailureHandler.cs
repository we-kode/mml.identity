using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client.Exceptions;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Identity.Middleware
{
  /// <summary>
  /// Answers requests that failed because of a transient database or message bus outage with 503 Service Unavailable.
  /// </summary>
  public class TransientFailureHandler(RequestDelegate next, ILogger<TransientFailureHandler> logger)
  {
    private const int RetryAfterSeconds = 5;

    /// <summary>
    /// Invokes the next middleware and converts transient infrastructure failures into a 503 response.
    /// </summary>
    /// <param name="context">The current http context.</param>
    public async Task Invoke(HttpContext context)
    {
      try
      {
        await next.Invoke(context);
      }
      catch (Exception ex) when (IsTransient(ex) && !context.Response.HasStarted)
      {
        logger.LogWarning("Request {Method} {Path} failed due to an unavailable infrastructure service: {Error}", context.Request.Method, context.Request.Path, ex.GetBaseException().Message);
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = RetryAfterSeconds.ToString();
      }
    }

    /// <summary>
    /// Determines whether the exception or one of its inner exceptions is a transient database or message bus failure.
    /// </summary>
    /// <param name="exception">The exception to be checked.</param>
    /// <returns>True if the failure is transient, otherwise false.</returns>
    public static bool IsTransient(Exception? exception)
    {
      var pending = new Stack<Exception>();
      if (exception != null)
      {
        pending.Push(exception);
      }

      while (pending.Count > 0)
      {
        var current = pending.Pop();
        if (current is RetryLimitExceededException or BrokerUnreachableException or AlreadyClosedException
          || current is PostgresException { SqlState: "57P01" or "57P02" or "57P03" }
          || (current is PostgresException postgres && postgres.SqlState.StartsWith("08", StringComparison.Ordinal))
          || current is NpgsqlException { IsTransient: true })
        {
          return true;
        }

        if (current is AggregateException aggregate)
        {
          foreach (var inner in aggregate.InnerExceptions)
          {
            pending.Push(inner);
          }
        }
        else if (current.InnerException != null)
        {
          pending.Push(current.InnerException);
        }
      }

      return false;
    }
  }
}
