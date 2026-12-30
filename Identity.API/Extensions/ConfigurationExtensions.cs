using Microsoft.Extensions.Configuration;
using System;

namespace Identity.Extensions;

/// <summary>
/// Reads values of the configuration.
/// </summary>
public static class ConfigurationExtensions
{
  /// <summary>
  /// Returns a value, without which the service cannot start.
  /// </summary>
  /// <param name="configuration">The configuration.</param>
  /// <param name="key">Key of the value.</param>
  /// <returns>The configured value.</returns>
  /// <exception cref="ArgumentNullException">The value is not configured.</exception>
  public static string GetRequired(this IConfiguration configuration, string key) => configuration[key] ?? throw new ArgumentNullException(key);

  /// <summary>
  /// Returns a number or the default value, if none is configured.
  /// </summary>
  /// <param name="configuration">The configuration.</param>
  /// <param name="key">Key of the value.</param>
  /// <param name="defaultValue">The value used, if none is configured.</param>
  public static int GetNumber(this IConfiguration configuration, string key, int defaultValue) => configuration[key] is { } value ? int.Parse(value) : defaultValue;
}
