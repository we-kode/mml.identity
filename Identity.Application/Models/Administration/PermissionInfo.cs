using System.Collections.Generic;

namespace Identity.Application.Models.Administration
{
  /// <summary>
  /// A permission that can be granted together with the permissions it depends on.
  /// </summary>
  /// <param name="key">Key of the permission.</param>
  /// <param name="requires">All permissions without which the permission is of no use.</param>
  public class PermissionInfo(string key, IReadOnlyCollection<string> requires)
  {
    /// <summary>
    /// Key of the permission.
    /// </summary>
    public string Key { get; } = key;

    /// <summary>
    /// All permissions without which the permission is of no use, e.g. viewing for editing.
    /// </summary>
    public IReadOnlyCollection<string> Requires { get; } = requires;
  }
}
