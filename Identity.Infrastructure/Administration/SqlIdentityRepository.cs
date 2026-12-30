using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.DBContext;
using Identity.DBContext.Models;
using Messages.Events;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Infrastructure.Administration;

public class SqlIdentityRepository(UserManager<IdentityUser<long>> userManager, Func<ApplicationDBContext> contextFactory, IRoleRepository roleRepository) : IIdentityRepository
{
  private const string ADMIN_ROLE = Roles.Admin;

  public async Task<User> CreateNewUser(string userName, string initPassword)
  {
    var login = new IdentityUser<long>
    {
      UserName = userName,
      NormalizedUserName = userName
    };

    var result = await userManager.CreateAsync(login).ConfigureAwait(false);
    if (!result.Succeeded)
    {
      throw new Exception($"User {userName} exists already");
    }

    await userManager.AddToRoleAsync(login, ADMIN_ROLE).ConfigureAwait(false);
    await userManager.AddPasswordAsync(login, initPassword).ConfigureAwait(false);

    return new User(login.Id, userName, true, login.EmailConfirmed);
  }

  public async Task<bool> UserExists(string userName, long? userId)
  {
    var result = await userManager.FindByNameAsync(userName).ConfigureAwait(false);
    return result != null && (!userId.HasValue || result.Id != userId.Value);
  }

  public Users ListUsers(long actualUserId, string? filter, int skip = List.Skip, int take = List.Take)
  {
    using var context = contextFactory();
    var adminRoleId = context.Roles.Where(role => role.Name == ADMIN_ROLE).FirstOrDefault()?.Id ?? 0;
    var query = context.Users
        .Where(user => string.IsNullOrEmpty(filter) || EF.Functions.ILike(user.UserName ?? string.Empty, $"%{filter}%"))
        .OrderBy(user => user.UserName);

    var count = query.Count();
    var users = query.Skip(skip).Take(take).ToList();
    var userIds = users.Select(user => user.Id).ToList();
    var admins = context.UserRoles.Where(ur => userIds.Contains(ur.UserId) && ur.RoleId == adminRoleId).Select(ur => ur.UserId).ToHashSet();
    var roles = context.UserRoles
      .Where(ur => userIds.Contains(ur.UserId) && ur.RoleId != adminRoleId)
      .Join(context.Roles, ur => ur.RoleId, role => role.Id, (ur, role) => new { ur.UserId, role.Id, role.Name })
      .OrderBy(r => r.Name)
      .ToLookup(r => r.UserId, r => new RoleReference(r.Id, r.Name ?? string.Empty));
    var items = users.Select(user => new User(
      user.Id,
      user.UserName ?? string.Empty,
      admins.Contains(user.Id),
      user.EmailConfirmed,
      user.Id != actualUserId,
      [.. roles[user.Id]]
    )).ToList();
    return new Users
    {
      TotalCount = count,
      Items = items
    };
  }

  public async Task<bool> UserExists(long id)
  {
    var result = await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false);
    return result != null;
  }

  public async Task<User> GetUser(long id)
  {
    return await ToModel(await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false)).ConfigureAwait(false);
  }

  public async Task<bool> Delete(long userId)
  {
    var user = await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
    if (user == null)
    {
      return true;
    }

    // Withdrawing the roles first also reports the change and keeps the last superadmin.
    if (!await roleRepository.SetUserRoles(userId, []).ConfigureAwait(false))
    {
      return false;
    }

    await DeleteSettings(userId).ConfigureAwait(false);
    await userManager.DeleteAsync(user).ConfigureAwait(false);
    // Reported again, because the event of the roles can be handled while the admin still exists.
    await ReportPermissionsChanged(userId).ConfigureAwait(false);
    return true;
  }

  public async Task UpdateUserName(long id, string name)
  {
    var user = await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false);
    if (user == null || user.UserName == name)
    {
      return;
    }
    user.UserName = name;
    user.NormalizedUserName = name;
    await userManager.UpdateAsync(user).ConfigureAwait(false);
  }

  public async Task<bool> UpdateUserPassword(long id, string oldPassword, string newPassword)
  {
    var user = await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false);
    if (user == null)
    {
      return false;
    }
    var result = await userManager.ChangePasswordAsync(user, oldPassword, newPassword).ConfigureAwait(false);
    if (result.Succeeded && !user.EmailConfirmed)
    {
      user.EmailConfirmed = true;
      await userManager.UpdateAsync(user).ConfigureAwait(false);
      await ReportPermissionsChanged(id).ConfigureAwait(false);
    }
    return result.Succeeded;
  }

  public async Task<bool> Validate(string name, string password)
  {
    var user = await userManager.FindByNameAsync(name).ConfigureAwait(false);
    if (user == null)
    {
      return false;
    }
    return await userManager.CheckPasswordAsync(user, password).ConfigureAwait(false);
  }

  public async Task<User> GetUser(string name)
  {
    return await ToModel(await userManager.FindByNameAsync(name).ConfigureAwait(false)).ConfigureAwait(false);
  }

  public async Task ResetPassword(long id, string changedPassword)
  {
    var user = await userManager.FindByIdAsync(id.ToString()).ConfigureAwait(false);
    if (user == null)
    {
      return;
    }
    user.EmailConfirmed = false;
    await userManager.UpdateAsync(user).ConfigureAwait(false);
    await userManager.RemovePasswordAsync(user).ConfigureAwait(false);
    await userManager.AddPasswordAsync(user, changedPassword).ConfigureAwait(false);
    await ReportPermissionsChanged(id).ConfigureAwait(false);
  }

  public async Task<bool> IsActive(long userId)
  {
    var user = await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
    return user != null && user.EmailConfirmed;
  }

  public async Task<string?> GetSettings(long userId)
  {
    using var context = contextFactory();
    return await context.AdminSettings.Where(s => s.UserId == userId).Select(s => s.Payload).FirstOrDefaultAsync().ConfigureAwait(false);
  }

  public async Task SaveSettings(long userId, string payload)
  {
    using var context = contextFactory();
    var setting = await context.AdminSettings.FirstOrDefaultAsync(s => s.UserId == userId).ConfigureAwait(false);
    if (setting == null)
    {
      setting = new AdminSetting { UserId = userId };
      context.AdminSettings.Add(setting);
    }

    setting.Payload = payload;
    setting.UpdatedAt = DateTime.UtcNow;
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task DeleteSettings(long userId)
  {
    using var context = contextFactory();
    context.AdminSettings.RemoveRange(context.AdminSettings.Where(s => s.UserId == userId));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task ReportPermissionsChanged(long userId)
  {
    using var context = contextFactory();
    context.OutboxMessages.Add(OutboxMessage.Create(new AdminPermissionsChanged(userId)));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  private async Task<User> ToModel(IdentityUser<long>? user)
  {
    var isAdmin = await userManager.IsInRoleAsync(user!, ADMIN_ROLE).ConfigureAwait(false);
    var roles = await roleRepository.GetUserRoles(user!.Id).ConfigureAwait(false);
    return new User(user.Id, user.UserName ?? string.Empty, isAdmin, user.EmailConfirmed, true, roles);
  }
}
