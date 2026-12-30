using System;
using System.Collections.Generic;

namespace Identity.Application.Contracts.Devices;

/// <summary>
/// Includes ids of tags for which the list should be filtered.
/// </summary>
public class TagFilter
{
  /// <summary>
  /// List of groups ids.
  /// </summary>
  public IList<Guid> Groups { get; set; }

  /// <summary>
  /// Show only new once.
  /// </summary>
  public bool OnlyNew { get; set; }

  /// <summary>
  /// Show only inactive.
  /// </summary>
  public bool Inactive { get; set; }

  /// <summary>
  /// Show only clients, which are online.
  /// </summary>
  public bool Online { get; set; }

  /// <summary>
  /// Show only clients, which wait for the approval.
  /// </summary>
  public bool Pending { get; set; }

  /// <summary>
  /// Names of the filters, which return the clients matching none of their values instead of one of them. Only <c>groups</c> can be
  /// inverted.
  /// </summary>
  public IList<string> Inverted { get; set; } = [];

  public TagFilter()
  {
    Groups = [];
  }
}
