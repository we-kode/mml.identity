using Microsoft.AspNetCore.Identity;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Identity.DBContext.Models
{
  /// <summary>
  /// The personal settings of one admin, deleted together with the admin.
  /// </summary>
  public class AdminSetting
  {
    /// <summary>
    /// Id of the admin.
    /// </summary>
    [Key]
    public long UserId { get; set; }

    /// <summary>
    /// The admin of the settings.
    /// </summary>
    public IdentityUser<long> User { get; set; } = null!;

    /// <summary>
    /// The settings as JSON object.
    /// </summary>
    [Column(TypeName = "jsonb")]
    public string Payload { get; set; } = null!;

    /// <summary>
    /// UTC timestamp of the last change.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
  }
}
