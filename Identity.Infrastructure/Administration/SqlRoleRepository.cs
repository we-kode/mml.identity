using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.DBContext;
using Messages.Events;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OutboxMessage = Identity.DBContext.Models.OutboxMessage;

namespace Identity.Infrastructure.Administration
{
  public class SqlRoleRepository(Func<ApplicationDBContext> contextFactory) : IRoleRepository
  {
    private static readonly string AdminRoleName = Normalize(Roles.Admin);
    private static readonly string SuperadminRoleName = Normalize(Roles.Superadmin);

    public async Task EnsureSuperadmin()
    {
      using var context = contextFactory();
      var superadmin = await context.Roles.FirstOrDefaultAsync(r => r.NormalizedName == SuperadminRoleName).ConfigureAwait(false);
      if (superadmin == null)
      {
        superadmin = new IdentityRole<long>(Roles.Superadmin) { NormalizedName = SuperadminRoleName, ConcurrencyStamp = Guid.NewGuid().ToString() };
        context.Roles.Add(superadmin);
        await context.SaveChangesAsync().ConfigureAwait(false);
      }

      // The permission is stored together with the assignments, so an interrupted setup is repeated, but never a finished one.
      if (!await context.RoleClaims.AnyAsync(c => c.RoleId == superadmin.Id && c.ClaimType == Permissions.ClaimType).ConfigureAwait(false))
      {
        context.RoleClaims.Add(new IdentityRoleClaim<long> { RoleId = superadmin.Id, ClaimType = Permissions.ClaimType, ClaimValue = Permissions.FullAccess });
        var adminIds = await AdminUserIds(context).ToListAsync().ConfigureAwait(false);
        context.UserRoles.AddRange(adminIds.Select(id => new IdentityUserRole<long> { UserId = id, RoleId = superadmin.Id }));
        if (adminIds.Count > 0)
        {
          context.OutboxMessages.Add(OutboxMessage.Create(new AdminPermissionsChanged(null)));
        }
      }

      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public AdminRoles ListRoles(string? filter, int skip = List.Skip, int take = List.Take)
    {
      using var context = contextFactory();
      var query = AdminRoleQuery(context)
        .Where(role => string.IsNullOrEmpty(filter) || EF.Functions.ILike(role.Name ?? string.Empty, $"%{filter}%"))
        .OrderBy(role => role.NormalizedName != SuperadminRoleName)
        .ThenBy(role => role.Name);

      var count = query.Count();
      var roles = query.Skip(skip).Take(take == -1 ? count : take).ToList();
      var roleIds = roles.Select(role => role.Id).ToList();
      var claims = context.RoleClaims
        .Where(c => roleIds.Contains(c.RoleId) && c.ClaimType == Permissions.ClaimType && c.ClaimValue != null)
        .ToLookup(c => c.RoleId, c => c.ClaimValue!);
      return new AdminRoles
      {
        TotalCount = count,
        Items = [.. roles.Select(role => new Role(role.Id, role.Name ?? string.Empty, [.. claims[role.Id]], role.NormalizedName == SuperadminRoleName))]
      };
    }

    public async Task<Role?> GetRole(long id)
    {
      using var context = contextFactory();
      var role = await AdminRoleQuery(context).FirstOrDefaultAsync(r => r.Id == id).ConfigureAwait(false);
      return role == null ? null : ToModel(context, role);
    }

    public async Task<bool> RoleExists(string name, long? id = null)
    {
      using var context = contextFactory();
      var normalized = Normalize(name);
      return await context.Roles.AnyAsync(r => r.NormalizedName == normalized && (!id.HasValue || r.Id != id.Value)).ConfigureAwait(false);
    }

    public async Task<Role> CreateRole(string name, IEnumerable<string> permissions)
    {
      using var context = contextFactory();
      var role = new IdentityRole<long>(name) { NormalizedName = Normalize(name), ConcurrencyStamp = Guid.NewGuid().ToString() };
      context.Roles.Add(role);
      await context.SaveChangesAsync().ConfigureAwait(false);
      context.RoleClaims.AddRange(Claims(role.Id, permissions));
      await context.SaveChangesAsync().ConfigureAwait(false);
      return ToModel(context, role);
    }

    public async Task UpdateRole(long id, string name, IEnumerable<string> permissions)
    {
      using var context = contextFactory();
      var role = await context.Roles.FirstAsync(r => r.Id == id).ConfigureAwait(false);
      role.Name = name;
      role.NormalizedName = Normalize(name);
      role.ConcurrencyStamp = Guid.NewGuid().ToString();
      context.RoleClaims.RemoveRange(context.RoleClaims.Where(c => c.RoleId == id && c.ClaimType == Permissions.ClaimType));
      context.RoleClaims.AddRange(Claims(id, permissions));
      var hasMembers = await context.UserRoles.AnyAsync(ur => ur.RoleId == id).ConfigureAwait(false);
      if (hasMembers)
      {
        context.OutboxMessages.Add(OutboxMessage.Create(new AdminPermissionsChanged(null)));
      }

      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task DeleteRole(long id)
    {
      using var context = contextFactory();
      var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == id).ConfigureAwait(false);
      if (role == null)
      {
        return;
      }

      var hasMembers = await context.UserRoles.AnyAsync(ur => ur.RoleId == id).ConfigureAwait(false);
      context.RoleClaims.RemoveRange(context.RoleClaims.Where(c => c.RoleId == id));
      context.UserRoles.RemoveRange(context.UserRoles.Where(ur => ur.RoleId == id));
      context.Roles.Remove(role);
      if (hasMembers)
      {
        context.OutboxMessages.Add(OutboxMessage.Create(new AdminPermissionsChanged(null)));
      }

      await context.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task<IList<RoleReference>> GetUserRoles(long userId)
    {
      using var context = contextFactory();
      return await AdminRoleQuery(context)
        .Where(role => context.UserRoles.Any(ur => ur.UserId == userId && ur.RoleId == role.Id))
        .OrderBy(role => role.Name)
        .Select(role => new RoleReference(role.Id, role.Name ?? string.Empty))
        .ToListAsync()
        .ConfigureAwait(false);
    }

    public async Task<bool> SetUserRoles(long userId, IEnumerable<long> roleIds)
    {
      var ids = roleIds.Distinct().ToList();
      while (true)
      {
        try
        {
          return await TrySetUserRoles(userId, ids).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
          // Another superadmin was withdrawn or the same assignment changed at the same time, so the current state is checked again.
        }
      }
    }

    private async Task<bool> TrySetUserRoles(long userId, List<long> ids)
    {
      using var context = contextFactory();
      var superadmin = await context.Roles.FirstOrDefaultAsync(r => r.NormalizedName == SuperadminRoleName).ConfigureAwait(false);
      if (superadmin != null && !ids.Contains(superadmin.Id)
        && await context.UserRoles.AnyAsync(ur => ur.RoleId == superadmin.Id && ur.UserId == userId).ConfigureAwait(false))
      {
        if (!await context.UserRoles.AnyAsync(ur => ur.RoleId == superadmin.Id && ur.UserId != userId).ConfigureAwait(false))
        {
          return false;
        }

        // The stamp is a concurrency token, so of several withdrawals at the same time only one is stored.
        superadmin.ConcurrencyStamp = Guid.NewGuid().ToString();
      }

      var adminRoleIds = AdminRoleQuery(context).Select(role => role.Id);
      context.UserRoles.RemoveRange(context.UserRoles.Where(ur => ur.UserId == userId && adminRoleIds.Contains(ur.RoleId)));
      var validIds = await adminRoleIds.Where(id => ids.Contains(id)).ToListAsync().ConfigureAwait(false);
      context.UserRoles.AddRange(validIds.Select(id => new IdentityUserRole<long> { UserId = userId, RoleId = id }));
      context.OutboxMessages.Add(OutboxMessage.Create(new AdminPermissionsChanged(userId)));
      await context.SaveChangesAsync().ConfigureAwait(false);
      return true;
    }

    public async Task<AdminPermissions> GetPermissions(long userId)
    {
      using var context = contextFactory();
      var isAdmin = await context.Users.AnyAsync(u => u.Id == userId).ConfigureAwait(false)
        && await AdminUserIds(context).AnyAsync(id => id == userId).ConfigureAwait(false);
      if (!isAdmin)
      {
        return new AdminPermissions([], false);
      }

      var roleIds = context.UserRoles.Where(ur => ur.UserId == userId).Select(ur => ur.RoleId);
      var permissions = await context.RoleClaims
        .Where(c => roleIds.Contains(c.RoleId) && c.ClaimType == Permissions.ClaimType && c.ClaimValue != null)
        .Select(c => c.ClaimValue!)
        .Distinct()
        .ToListAsync()
        .ConfigureAwait(false);
      var isSuperadmin = await context.Roles.AnyAsync(r => r.NormalizedName == SuperadminRoleName && roleIds.Contains(r.Id)).ConfigureAwait(false);
      return new AdminPermissions(permissions, isSuperadmin);
    }

    public async Task<int> CountSuperadmins()
    {
      using var context = contextFactory();
      var superadminId = await SuperadminId(context).ConfigureAwait(false);
      return await context.UserRoles.CountAsync(ur => ur.RoleId == superadminId).ConfigureAwait(false);
    }

    public async Task<long> GetSuperadminRoleId()
    {
      using var context = contextFactory();
      return await SuperadminId(context).ConfigureAwait(false);
    }

    private static string Normalize(string name) => name.Trim().ToUpperInvariant();

    private static IQueryable<IdentityRole<long>> AdminRoleQuery(ApplicationDBContext context)
      => context.Roles.Where(role => role.NormalizedName != AdminRoleName);

    private static IQueryable<long> AdminUserIds(ApplicationDBContext context)
    {
      var adminRoleId = context.Roles.Where(r => r.NormalizedName == AdminRoleName).Select(r => r.Id);
      return context.UserRoles.Where(ur => adminRoleId.Contains(ur.RoleId)).Select(ur => ur.UserId);
    }

    private static Task<long> SuperadminId(ApplicationDBContext context)
      => context.Roles.Where(r => r.NormalizedName == SuperadminRoleName).Select(r => r.Id).FirstOrDefaultAsync();

    private static IEnumerable<IdentityRoleClaim<long>> Claims(long roleId, IEnumerable<string> permissions)
      => permissions.Distinct().Select(p => new IdentityRoleClaim<long> { RoleId = roleId, ClaimType = Permissions.ClaimType, ClaimValue = p });

    private static Role ToModel(ApplicationDBContext context, IdentityRole<long> role)
    {
      var permissions = context.RoleClaims
        .Where(c => c.RoleId == role.Id && c.ClaimType == Permissions.ClaimType && c.ClaimValue != null)
        .Select(c => c.ClaimValue!)
        .ToList();
      return new Role(role.Id, role.Name ?? string.Empty, permissions, role.NormalizedName == SuperadminRoleName);
    }
  }
}
