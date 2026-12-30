using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Identity.Contracts.Administration
{
  /// <summary>
  /// Auhtorization information of one user.
  /// </summary>
  /// <remarks>
  /// Creates instance
  /// </remarks>
  /// <param name="name">The username</param>
  /// <param name="password">The password</param>
  public class UserCreationRequest(string name, string? password = null)
  {
    /// <summary>
    /// The username
    /// </summary>
    [Required(ErrorMessageResourceName = nameof(Resources.ValidationMessages.Required), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
    public string Name { get; set; } = name;

    /// <summary>
    /// the password
    /// </summary>
    [MinLength(12, ErrorMessageResourceName = nameof(Resources.ValidationMessages.MinLength), ErrorMessageResourceType = typeof(Resources.ValidationMessages))]
    public string? Password { get; set; } = password;

    /// <summary>
    /// Ids of the admin roles to be assigned. Null keeps the current roles.
    /// </summary>
    public IList<long>? Roles { get; set; }
  }
}
