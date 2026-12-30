namespace Identity.Application.Models.Devices
{
  /// <summary>
  /// Represents an application client, which is just created.
  /// </summary>
  public class ApplicationClient
  {
    /// <summary>
    /// the client id
    /// </summary>
    public string ClientId { get; set; }

    /// <summary>
    /// client secret
    /// </summary>
    public string ClientSecret { get; set; }

    /// <summary>
    /// Inits client
    /// </summary>
    /// <param name="clientId"></param>
    /// <param name="clientSecret"></param>
    public ApplicationClient(string clientId, string clientSecret)
    {
      ClientId = clientId;
      ClientSecret = clientSecret;
    }
  }
}
