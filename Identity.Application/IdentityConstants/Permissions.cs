using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Identity.Application.IdentityConstants
{
  /// <summary>
  /// All permissions that can be granted to admin roles. The area of a permission is the part before its last dot.
  /// </summary>
  public static class Permissions
  {
    /// <summary>
    /// Claim type of the permissions stored on roles.
    /// </summary>
    public const string ClaimType = "mml.permission";

    /// <summary>
    /// Permission value that grants every permission, including permissions added in later versions.
    /// </summary>
    public const string FullAccess = "*";

    /// <summary>
    /// Record permissions.
    /// </summary>
    public static class Records
    {
      public const string View = "records.view";
      public const string Upload = "records.upload";
      public const string Edit = "records.edit";
      public const string Delete = "records.delete";
      public const string AssignGroups = "records.assignGroups";
      public const string Lock = "records.lock";
      public const string Sync = "records.sync";
      public const string Backup = "records.backup";
    }

    /// <summary>
    /// Transcript permissions.
    /// </summary>
    public static class Transcripts
    {
      public const string View = "transcripts.view";
      public const string Edit = "transcripts.edit";
      public const string Export = "transcripts.export";
    }

    /// <summary>
    /// Permissions to manage genres.
    /// </summary>
    public static class Genres
    {
      public const string View = "genres.view";
      public const string Create = "genres.create";
      public const string Edit = "genres.edit";
      public const string Delete = "genres.delete";
    }

    /// <summary>
    /// Permissions to manage artists.
    /// </summary>
    public static class Artists
    {
      public const string View = "artists.view";
      public const string Create = "artists.create";
      public const string Edit = "artists.edit";
      public const string Delete = "artists.delete";
    }

    /// <summary>
    /// Permissions to manage albums.
    /// </summary>
    public static class Albums
    {
      public const string View = "albums.view";
      public const string Create = "albums.create";
      public const string Edit = "albums.edit";
      public const string Delete = "albums.delete";
    }

    /// <summary>
    /// Permissions to manage the cover library.
    /// </summary>
    public static class Covers
    {
      public const string View = "covers.view";
      public const string Create = "covers.create";
      public const string Edit = "covers.edit";
      public const string Delete = "covers.delete";
    }

    /// <summary>
    /// Share link permissions.
    /// </summary>
    public static class Share
    {
      public const string Create = "share.create";
    }

    /// <summary>
    /// Group permissions.
    /// </summary>
    public static class Groups
    {
      public const string View = "groups.view";
      public const string Create = "groups.create";
      public const string Edit = "groups.edit";
      public const string Delete = "groups.delete";
    }

    /// <summary>
    /// Client permissions.
    /// </summary>
    public static class Clients
    {
      public const string View = "clients.view";
      public const string Register = "clients.register";
      public const string Edit = "clients.edit";
      public const string Delete = "clients.delete";
      public const string AssignGroups = "clients.assignGroups";
      public const string Statistics = "clients.statistics";
    }

    /// <summary>
    /// Livestream permissions.
    /// </summary>
    public static class Livestreams
    {
      public const string View = "livestreams.view";
      public const string Create = "livestreams.create";
      public const string Edit = "livestreams.edit";
      public const string Delete = "livestreams.delete";
      public const string Control = "livestreams.control";
      public const string Credentials = "livestreams.credentials";
      public const string AssignGroups = "livestreams.assignGroups";
    }

    /// <summary>
    /// Announcement permissions.
    /// </summary>
    public static class Announcements
    {
      public const string View = "announcements.view";
      public const string Create = "announcements.create";
      public const string Edit = "announcements.edit";
      public const string Delete = "announcements.delete";
      public const string AssignGroups = "announcements.assignGroups";
    }

    /// <summary>
    /// Share rule permissions.
    /// </summary>
    public static class ShareRules
    {
      public const string View = "shareRules.view";
      public const string Create = "shareRules.create";
      public const string Edit = "shareRules.edit";
      public const string Delete = "shareRules.delete";
    }

    /// <summary>
    /// Statistics permissions.
    /// </summary>
    public static class Statistics
    {
      public const string View = "statistics.view";
      public const string Export = "statistics.export";
    }

    /// <summary>
    /// Permissions for linked instances.
    /// </summary>
    public static class FederationPeers
    {
      public const string View = "federation.peers.view";
      public const string Register = "federation.peers.register";
      public const string Approve = "federation.peers.approve";
      public const string Unlink = "federation.peers.unlink";
      public const string Address = "federation.peers.address";
    }

    /// <summary>
    /// Permissions for federation invitations.
    /// </summary>
    public static class FederationInvitations
    {
      public const string View = "federation.invitations.view";
      public const string Create = "federation.invitations.create";
      public const string Delete = "federation.invitations.delete";
    }

    /// <summary>
    /// Permissions for federation rules.
    /// </summary>
    public static class FederationRules
    {
      public const string View = "federation.rules.view";
      public const string Create = "federation.rules.create";
      public const string Edit = "federation.rules.edit";
      public const string Delete = "federation.rules.delete";
    }

    /// <summary>
    /// Permissions for the federation audit log.
    /// </summary>
    public static class FederationAudit
    {
      public const string View = "federation.audit.view";
      public const string Delete = "federation.audit.delete";
    }

    /// <summary>
    /// Permissions for AI jobs.
    /// </summary>
    public static class AiJobs
    {
      public const string View = "ai.jobs.view";
      public const string Start = "ai.jobs.start";
      public const string Cancel = "ai.jobs.cancel";
      public const string Reprocess = "ai.jobs.reprocess";
    }

    /// <summary>
    /// Permissions for AI prompt templates.
    /// </summary>
    public static class AiTemplates
    {
      public const string View = "ai.templates.view";
      public const string Create = "ai.templates.create";
      public const string Edit = "ai.templates.edit";
      public const string Delete = "ai.templates.delete";
    }

    /// <summary>
    /// Permissions for AI genres.
    /// </summary>
    public static class AiGenres
    {
      public const string View = "ai.genres.view";
      public const string Edit = "ai.genres.edit";
    }

    /// <summary>
    /// Permissions to change global settings.
    /// </summary>
    public static class Settings
    {
      public const string Compression = "settings.compression";
      public const string UploadValidation = "settings.uploadValidation";
      public const string Share = "settings.share";
      public const string Ai = "settings.ai";
      public const string Federation = "settings.federation";
      public const string Storage = "settings.storage";
      public const string Statistics = "settings.statistics";
      public const string Backup = "settings.backup";
    }

    /// <summary>
    /// Admin account permissions.
    /// </summary>
    public static class Admins
    {
      public const string View = "admins.view";
      public const string Create = "admins.create";
      public const string Edit = "admins.edit";
      public const string Delete = "admins.delete";
      public const string AssignRoles = "admins.assignRoles";
    }

    /// <summary>
    /// Role permissions.
    /// </summary>
    public static class RoleManagement
    {
      public const string View = "roles.view";
      public const string Create = "roles.create";
      public const string Edit = "roles.edit";
      public const string Delete = "roles.delete";
    }

    /// <summary>
    /// All permissions in declaration order.
    /// </summary>
    public static readonly IReadOnlyList<string> All = [.. typeof(Permissions)
      .GetNestedTypes()
      .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
      .Where(field => field.IsLiteral)
      .Select(field => (string)field.GetRawConstantValue()!)];

    /// <summary>
    /// Returns all permissions without which the given permission is of no use. Every permission of an area needs the permission
    /// to view the area.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <returns>The direct and indirect requirements without the permission itself.</returns>
    public static IReadOnlyCollection<string> Requirements(string permission)
    {
      var requirements = new HashSet<string>();
      var pending = new Queue<string>(DirectRequirements(permission));
      while (pending.TryDequeue(out var required))
      {
        if (requirements.Add(required))
        {
          foreach (var next in DirectRequirements(required))
          {
            pending.Enqueue(next);
          }
        }
      }

      return requirements;
    }

    /// <summary>
    /// Determines whether the given value is a known permission or <see cref="FullAccess"/>.
    /// </summary>
    /// <param name="permission">The value to check.</param>
    /// <returns>True, if the value can be granted to a role.</returns>
    public static bool IsValid(string permission) => permission == FullAccess || All.Contains(permission);

    private static IEnumerable<string> DirectRequirements(string permission)
    {
      switch (permission)
      {
        case Transcripts.View or Share.Create:
          return [Records.View];
        case Clients.Statistics:
          return [Statistics.View];
        case Clients.Register:
          // The registration names the device, assigns its groups and takes over or deletes the old device of the user.
          return [Clients.View, Clients.Edit, Clients.AssignGroups, Clients.Delete];
        case FederationRules.Create or FederationRules.Edit:
          return [FederationRules.View, FederationPeers.View];
        default:
          var view = $"{permission[..(permission.LastIndexOf('.') + 1)]}view";
          return view != permission && All.Contains(view) ? [view] : [];
      }
    }
  }
}
