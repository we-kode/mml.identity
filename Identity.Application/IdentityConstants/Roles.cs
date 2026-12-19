namespace Identity.Application.IdentityConstants
{
  /// <summary>
  /// All available roles
  /// </summary>
  public static class Roles
  {
    /// <summary>
    /// Admin role
    /// </summary>
    public const string Admin = "Admin";

    /// <summary>
    /// Protected admin role with full access. At least one admin always has this role.
    /// </summary>
    public const string Superadmin = "Superadmin";

    /// <summary>
    /// Client role
    /// </summary>
    public const string Client = "Client";
  }
}
