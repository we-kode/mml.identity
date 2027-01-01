using Identity.Application.IdentityConstants.Devices;
using Identity.Services.Authentication;
using System;
using Xunit;

namespace IdentityService.Test.Devices;

public class TokenNoncesTests
{
  private sealed class Clock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => Now;
  }

  [Fact]
  public void Nonce_IsUsedOnceAndExpires()
  {
    var clock = new Clock();
    var nonces = new TokenNonces(clock);
    var nonce = nonces.Create();
    var late = nonces.Create();

    Assert.True(nonces.IsValid(nonce));
    Assert.True(nonces.TryUse(nonce));
    Assert.False(nonces.TryUse(nonce));

    clock.Now += TokenRequests.NonceLifetime + TimeSpan.FromSeconds(2);
    Assert.False(nonces.TryUse(late));
  }

  [Theory]
  [InlineData("")]
  [InlineData("abc")]
  [InlineData("not base64!")]
  public void ForeignNonce_IsInvalid(string nonce)
  {
    var nonces = new TokenNonces(TimeProvider.System);

    Assert.False(nonces.IsValid(nonce));
    Assert.False(nonces.IsValid(new TokenNonces(TimeProvider.System).Create()));
  }
}
