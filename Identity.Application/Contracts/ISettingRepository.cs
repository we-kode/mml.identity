using System.Threading.Tasks;

namespace Identity.Application.Contracts;

/// <summary>
/// Stores the global settings.
/// </summary>
public interface ISettingRepository
{
  /// <summary>
  /// Loads a setting.
  /// </summary>
  /// <param name="key">Key of the setting.</param>
  /// <returns>The value or null, if the setting was never stored.</returns>
  string? Get(string key);

  /// <summary>
  /// Stores a setting.
  /// </summary>
  /// <param name="key">Key of the setting.</param>
  /// <param name="value">The value.</param>
  Task Save(string key, string value);
}
