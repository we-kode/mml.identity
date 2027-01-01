using System;
using System.Security.Cryptography;
using System.Text;

namespace Identity.Application.Utils;

/// <summary>
/// Verifies the signatures, with which registered clients authenticate.
/// </summary>
public static class ClientSignature
{
  /// <summary>
  /// Checks whether the value is a public RSA key.
  /// </summary>
  /// <param name="publicKey">The base64 encoded key.</param>
  /// <returns>True, if signatures can be verified with the key.</returns>
  public static bool IsPublicKey(string publicKey)
  {
    try
    {
      using var rsa = Import(publicKey);
      return true;
    }
    catch (Exception e) when (e is CryptographicException or FormatException)
    {
      return false;
    }
  }

  /// <summary>
  /// Checks whether a login request was signed by the client. The signed text is
  /// <c>{"grant_type":"client_credentials","client_id":"...","client_secret":"..."}</c>.
  /// </summary>
  /// <param name="clientId">Id of the client.</param>
  /// <param name="clientSecret">Secret of the client.</param>
  /// <param name="signature">The base64 encoded signature.</param>
  /// <param name="publicKey">The base64 encoded public key of the client.</param>
  /// <returns>True, if the signature is valid.</returns>
  public static bool IsValid(string? clientId, string? clientSecret, string signature, string publicKey, string? nonce = null)
  {
    var signedNonce = nonce == null ? string.Empty : $",\"client_nonce\":\"{nonce}\"";
    var content = $"{{\"grant_type\":\"client_credentials\",\"client_id\":\"{clientId}\",\"client_secret\":\"{clientSecret}\"{signedNonce}}}";
    try
    {
      using var rsa = Import(publicKey);
      return rsa.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(signature), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1);
    }
    catch (FormatException)
    {
      return false;
    }
  }

  private static RSA Import(string publicKey)
  {
    var rsa = RSA.Create();
    try
    {
      rsa.ImportRSAPublicKey(Convert.FromBase64String(publicKey), out _);
      return rsa;
    }
    catch
    {
      rsa.Dispose();
      throw;
    }
  }
}
