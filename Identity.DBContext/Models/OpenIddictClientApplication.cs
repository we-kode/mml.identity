using OpenIddict.EntityFrameworkCore.Models;
using System;
using System.Collections.Generic;

namespace Identity.DBContext.Models;

public class OpenIddictClientApplication : OpenIddictEntityFrameworkCoreApplication<string, OpenIddictClientAuthorization, OpenIddictClientToken>
{
  public string? PublicKey { get; set; }
  public string DeviceIdentifier { get; set; } = string.Empty;
  public DateTime LastTokenRefreshDate { get; set; }
  public DateTime RegistrationDate { get; set; }

  /// <summary>
  /// Whether the client signed a nonce before, so requests without one are refused.
  /// </summary>
  public bool NonceRequired { get; set; }

  /// <summary>
  /// Whether an admin approved the client. Until then it receives no data. Clients registered before this existed are approved.
  /// </summary>
  public bool Approved { get; set; } = true;

  /// <summary>
  /// How the code has to be confirmed before the approval, 0 if it is not needed anymore.
  /// </summary>
  public int Confirmation { get; set; }

  /// <summary>
  /// The code shown on the device until it is confirmed.
  /// </summary>
  public string? ConfirmationCode { get; set; }

  /// <summary>
  /// Whether the app of the device is able to show the code.
  /// </summary>
  public bool ShowsCode { get; set; }

  /// <summary>
  /// Number of wrong codes entered by admins.
  /// </summary>
  public int WrongCodes { get; set; }

  public ICollection<Group> Groups { get; set; } = [];
}
