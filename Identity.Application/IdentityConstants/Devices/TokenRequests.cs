using System;

namespace Identity.Application.IdentityConstants.Devices;

/// <summary>
/// Parameters, errors and limits of the token requests of devices.
/// </summary>
public static class TokenRequests
{
  /// <summary>
  /// The parameter with the nonce signed by the client.
  /// </summary>
  public const string ClientNonce = "client_nonce";

  /// <summary>
  /// Error of a request, whose nonce is unknown, expired or used. The client repeats it with a new nonce.
  /// </summary>
  public const string InvalidNonce = "invalid_nonce";

  /// <summary>
  /// Error of a request without nonce of a client, which signed one before.
  /// </summary>
  public const string NonceRequired = "nonce_required";

  /// <summary>
  /// Time, in which a nonce has to be used.
  /// </summary>
  public static readonly TimeSpan NonceLifetime = TimeSpan.FromMinutes(2);
}
