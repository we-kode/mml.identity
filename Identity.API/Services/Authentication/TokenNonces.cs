using Identity.Application.IdentityConstants.Devices;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace Identity.Services.Authentication;

/// <summary>
/// Issues the nonces devices sign their token requests with, so a captured request cannot be sent again.
/// </summary>
public class TokenNonces(TimeProvider time)
{
  private const int RandomSize = 16;
  private const int PayloadSize = RandomSize + sizeof(long);

  private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
  private readonly MemoryCache used = new(new MemoryCacheOptions());

  /// <summary>
  /// Creates a nonce.
  /// </summary>
  /// <returns>The nonce.</returns>
  public string Create()
  {
    var nonce = new byte[PayloadSize + HMACSHA256.HashSizeInBytes];
    RandomNumberGenerator.Fill(nonce.AsSpan(0, RandomSize));
    BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(RandomSize), time.GetUtcNow().Add(TokenRequests.NonceLifetime).ToUnixTimeSeconds());
    HMACSHA256.HashData(key, nonce.AsSpan(0, PayloadSize), nonce.AsSpan(PayloadSize));
    return Base64Url.EncodeToString(nonce);
  }

  /// <summary>
  /// Determines if a nonce was issued by this service and is neither expired nor used.
  /// </summary>
  /// <param name="nonce">The nonce of a request.</param>
  /// <returns>True, if the nonce can be used.</returns>
  public bool IsValid(string nonce)
  {
    var bytes = new byte[PayloadSize + HMACSHA256.HashSizeInBytes];
    return Base64Url.IsValid(nonce, out var length)
      && length == bytes.Length
      && Base64Url.TryDecodeFromChars(nonce, bytes, out _)
      && CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, bytes.AsSpan(0, PayloadSize)), bytes.AsSpan(PayloadSize))
      && BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(RandomSize)) >= time.GetUtcNow().ToUnixTimeSeconds()
      && !used.TryGetValue(Identifier(bytes), out _);
  }

  /// <summary>
  /// Uses a valid nonce. Of several requests with the same nonce only one succeeds.
  /// </summary>
  /// <param name="nonce">The nonce of a request.</param>
  /// <returns>True, if the nonce was not used before.</returns>
  public bool TryUse(string nonce)
  {
    lock (used)
    {
      if (!IsValid(nonce))
      {
        return false;
      }

      used.Set(Identifier(Base64Url.DecodeFromChars(nonce)), true, TokenRequests.NonceLifetime + TimeSpan.FromMinutes(1));
      return true;
    }
  }

  // The same nonce can be encoded differently, so its content identifies it.
  private static string Identifier(byte[] nonce) => Convert.ToHexString(nonce.AsSpan(0, RandomSize));
}
