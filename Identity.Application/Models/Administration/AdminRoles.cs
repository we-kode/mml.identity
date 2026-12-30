using System.Collections.Generic;

namespace Identity.Application.Models.Administration
{
  /// <summary>
  /// List of admin roles
  /// </summary>
  public class AdminRoles
  {
    /// <summary>
    /// The total count of available roles.
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// One chunk of loaded roles.
    /// </summary>
    public IList<Role> Items { get; set; } = [];
  }
}
