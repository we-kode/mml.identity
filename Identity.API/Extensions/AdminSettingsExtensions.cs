using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Identity.Extensions;

/// <summary>
/// Validates the personal settings of admins.
/// </summary>
public static partial class AdminSettingsExtensions
{
  private const int MaxLength = 16 * 1024;

  /// <summary>
  /// Checks whether the settings are a JSON object with simple values of at most 16 KB, whose keys are letters, digits and underscores.
  /// </summary>
  /// <param name="settings">The settings to be checked.</param>
  /// <returns>True, if the settings can be stored.</returns>
  public static bool IsValidSettings(this JsonElement settings) =>
    settings.ValueKind == JsonValueKind.Object
    && settings.GetRawText().Length <= MaxLength
    && settings.EnumerateObject().All(p => Key().IsMatch(p.Name) && p.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array));

  [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
  private static partial Regex Key();
}
