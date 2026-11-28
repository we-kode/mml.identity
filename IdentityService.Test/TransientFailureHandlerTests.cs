using Identity.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using Rebus.Exceptions;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace IdentityService.Test;

public class TransientFailureHandlerTests
{
  public static TheoryData<Exception> TransientExceptions() =>
  [
    new PostgresException("terminating connection due to administrator command", "FATAL", "FATAL", "57P01"),
    new PostgresException("crash shutdown", "FATAL", "FATAL", "57P02"),
    new PostgresException("cannot connect now", "FATAL", "FATAL", "57P03"),
    new PostgresException("connection failure", "FATAL", "FATAL", "08006"),
    new NpgsqlException("connection lost", new IOException()),
    new RetryLimitExceededException("retry limit exceeded"),
    new BrokerUnreachableException(new IOException()),
    new AlreadyClosedException(new ShutdownEventArgs(ShutdownInitiator.Peer, 320, "closed")),
    new RebusApplicationException(new BrokerUnreachableException(new IOException()), "publish failed"),
    new InvalidOperationException("wrapped", new PostgresException("terminating", "FATAL", "FATAL", "57P01")),
    new AggregateException(new ArgumentException(), new RetryLimitExceededException("retry limit exceeded")),
  ];

  public static TheoryData<Exception> NonTransientExceptions() =>
  [
    new PostgresException("duplicate key", "ERROR", "ERROR", "23505"),
    new NpgsqlException("invalid"),
    new InvalidOperationException("invalid", new ArgumentException()),
    new RebusApplicationException("publish failed"),
  ];

  [Theory]
  [MemberData(nameof(TransientExceptions))]
  public void IsTransient_DetectsInfrastructureFailures(Exception exception)
  {
    Assert.True(TransientFailureHandler.IsTransient(exception));
  }

  [Theory]
  [MemberData(nameof(NonTransientExceptions))]
  public void IsTransient_IgnoresOtherFailures(Exception exception)
  {
    Assert.False(TransientFailureHandler.IsTransient(exception));
  }

  [Fact]
  public async Task Invoke_ReturnsServiceUnavailableForTransientFailure()
  {
    var context = new DefaultHttpContext();
    var handler = CreateHandler(new RetryLimitExceededException("retry limit exceeded"));

    await handler.Invoke(context);

    Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    Assert.Equal("5", context.Response.Headers.RetryAfter.ToString());
  }

  [Fact]
  public async Task Invoke_RethrowsNonTransientFailure()
  {
    var handler = CreateHandler(new InvalidOperationException());

    await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Invoke(new DefaultHttpContext()));
  }

  [Fact]
  public async Task Invoke_RethrowsTransientFailureWhenResponseStarted()
  {
    var context = new DefaultHttpContext();
    var responseFeature = new Mock<IHttpResponseFeature>();
    responseFeature.SetupGet(f => f.HasStarted).Returns(true);
    responseFeature.SetupGet(f => f.Headers).Returns(new HeaderDictionary());
    context.Features.Set(responseFeature.Object);
    var handler = CreateHandler(new RetryLimitExceededException("retry limit exceeded"));

    await Assert.ThrowsAsync<RetryLimitExceededException>(() => handler.Invoke(context));
  }

  private static TransientFailureHandler CreateHandler(Exception exception) =>
    new(_ => throw exception, NullLogger<TransientFailureHandler>.Instance);
}
