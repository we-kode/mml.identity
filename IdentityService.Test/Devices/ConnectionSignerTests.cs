using Identity.Application.Services.Devices;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace IdentityService.Test.Devices;

public class ConnectionSignerTests
{
  [Fact]
  public void Load_WithoutWritableFolder_StillStarts()
  {
    using var signer = ConnectionSigner.Load(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", "key.pem"));

    Assert.NotEmpty(signer.Sign("media.example.com", "app"));
  }

  [Fact]
  public void Load_KeepsTheKeyAndSignsWithIt()
  {
    var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pem");
    try
    {
      using var first = ConnectionSigner.Load(path);
      using var second = ConnectionSigner.Load(path);
      Assert.Equal(first.PublicKey, second.PublicKey);

      var point = Convert.FromBase64String(second.PublicKey);
      using var key = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = point[1..33], Y = point[33..] } });
      var signature = Convert.FromBase64String(first.Sign("media.example.com", "app"));
      Assert.True(key.VerifyData(Encoding.UTF8.GetBytes("mml-connection-v1\nmedia.example.com\napp"), signature, HashAlgorithmName.SHA256));
      Assert.False(key.VerifyData(Encoding.UTF8.GetBytes("mml-connection-v1\nevil.example.com\napp"), signature, HashAlgorithmName.SHA256));
    }
    finally
    {
      File.Delete(path);
    }
  }
}
