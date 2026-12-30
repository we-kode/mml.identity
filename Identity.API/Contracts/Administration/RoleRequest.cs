using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Identity.Contracts.Administration
{
  /// <summary>
  /// Name and permissions of an admin role to be created or changed.
  /// </summary>
  public class RoleRequest
  {
    /// <summary>
    /// Name of the role.
    /// </summary>
    [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
    [MaxLength(256)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Granted permissions. The full access value grants every permission.
    /// </summary>
    public IList<string> Permissions { get; set; } = [];
  }
}
