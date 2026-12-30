namespace Identity.Application.Models.Administration
{
  /// <summary>
  /// Id and name of a role assigned to an admin.
  /// </summary>
  /// <param name="id">Id of the role.</param>
  /// <param name="name">Name of the role.</param>
  public class RoleReference(long id, string name)
  {
    /// <summary>
    /// Id of the role.
    /// </summary>
    public long Id { get; } = id;

    /// <summary>
    /// Name of the role.
    /// </summary>
    public string Name { get; } = name;
  }
}
