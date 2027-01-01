using Identity.Application.Utils;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Identity.Application.Services.Devices;

/// <summary>
/// Signs the connection settings shown as QR code, so registered devices recognize the codes of their own server.
/// </summary>
public sealed class ConnectionSigner : IDisposable
{
  private const string FilePath = "/secrets/wekode.mml.connection.pem";
  private readonly ECDsa key;

  private ConnectionSigner(ECDsa key)
  {
    this.key = key;
    var point = key.ExportParameters(false).Q;
    PublicKey = Convert.ToBase64String([4, .. point.X!, .. point.Y!]);
  }

  /// <summary>
  /// The public key as base64 encoded uncompressed point on the curve P-256.
  /// </summary>
  public string PublicKey { get; }

  /// <summary>
  /// Creates a signer with a key, which is not stored.
  /// </summary>
  /// <returns>The signer.</returns>
  public static ConnectionSigner Create() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

  /// <summary>
  /// Loads the stored key or stores a new one on the first start. If it can not be stored, the key is only valid until the next start.
  /// </summary>
  /// <param name="path">The path of the key.</param>
  /// <returns>The signer.</returns>
  public static ConnectionSigner Load(string path = FilePath)
  {
    var secret = SecretReader.Read("SIGN_SECRET");
    if (!File.Exists(path))
    {
      var created = Create();
      var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
      if (!OperatingSystem.IsWindows())
      {
        options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
      }

      try
      {
        using var writer = new StreamWriter(path, options);
        writer.Write(string.IsNullOrEmpty(secret)
          ? created.key.ExportPkcs8PrivateKeyPem()
          : created.key.ExportEncryptedPkcs8PrivateKeyPem(secret, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000)));
      }
      catch (Exception e) when (e is IOException or UnauthorizedAccessException)
      {
        Console.WriteLine($"The key of the connection settings can not be stored in '{path}': {e.Message}");
      }

      return created;
    }

    var pem = File.ReadAllText(path);
    var key = ECDsa.Create();
    if (pem.Contains("ENCRYPTED PRIVATE KEY", StringComparison.Ordinal))
    {
      key.ImportFromEncryptedPem(pem, secret);
    }
    else
    {
      key.ImportFromPem(pem);
    }

    return new ConnectionSigner(key);
  }

  /// <summary>
  /// Signs connection settings.
  /// </summary>
  /// <param name="serverName">The server the devices should connect to.</param>
  /// <param name="appKey">The key of the app.</param>
  /// <returns>The base64 encoded signature.</returns>
  public string Sign(string serverName, string appKey) =>
    Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"mml-connection-v1\n{serverName}\n{appKey}"), HashAlgorithmName.SHA256));

  /// <inheritdoc/>
  public void Dispose() => key.Dispose();
}
