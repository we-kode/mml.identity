using System.ComponentModel.DataAnnotations;

namespace Identity.DBContext.Models;

/// <summary>
/// A global setting.
/// </summary>
public class Setting
{
  /// <summary>
  /// Key of the setting.
  /// </summary>
  [Key]
  public string Key { get; set; } = null!;

  /// <summary>
  /// Value of the setting.
  /// </summary>
  public string Value { get; set; } = null!;
}
