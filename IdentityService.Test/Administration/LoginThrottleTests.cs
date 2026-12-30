using Identity.Application.IdentityConstants.Administration;
using Identity.Application.Services.Administration;
using System;
using System.Net;
using Xunit;

namespace IdentityService.Test.Administration;

public class LoginThrottleTests
{
  private sealed class Clock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => Now;
  }

  private static readonly IPAddress Attacker = IPAddress.Parse("203.0.113.7");
  private readonly Clock clock = new();

  [Fact]
  public void FailedLogins_WaitLongerEachTime_WithoutLockingOthersOut()
  {
    var throttle = new LoginThrottle(clock);
    for (var i = 0; i < LoginLimits.FreeAttempts; i++)
    {
      Assert.Null(throttle.Start("admin", Attacker));
    }

    var first = throttle.Start("ADMIN ", Attacker);
    Assert.NotNull(first);
    Assert.Null(throttle.Start("admin", IPAddress.Parse("198.51.100.1")));
    Assert.Null(throttle.Start("other", Attacker));

    clock.Now += first.Value;
    Assert.Null(throttle.Start("admin", Attacker));
    Assert.True(throttle.Start("admin", Attacker) > first);
  }

  [Fact]
  public void SuccessfulLogin_ForgetsFailedOnes()
  {
    var throttle = new LoginThrottle(clock);
    for (var i = 0; i < LoginLimits.MaxAttemptsPerAddress * 2; i++)
    {
      Assert.Null(throttle.Start("admin", Attacker));
      throttle.Succeeded("admin", Attacker);
    }
  }

  [Theory]
  [InlineData("203.0.113.7", "203.0.113.7")]
  [InlineData("2001:db8::1", "2001:db8::ffff:1")]
  public void ManyNamesFromOneAddress_AreLimited(string first, string second)
  {
    var throttle = new LoginThrottle(clock);
    for (var i = 0; i < LoginLimits.MaxAttemptsPerAddress; i++)
    {
      Assert.Null(throttle.Start($"admin{i}", IPAddress.Parse(first)));
    }

    Assert.Equal(LoginLimits.MaxWait, throttle.Start("next", IPAddress.Parse(second)));
    clock.Now += LoginLimits.MaxWait;
    Assert.Null(throttle.Start("next", IPAddress.Parse(second)));
  }
}
