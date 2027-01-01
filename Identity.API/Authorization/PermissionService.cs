using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using OpenIddict.Abstractions;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Identity.Authorization;

/// <summary>
/// Provides the current permissions of admins. They are never cached, so that changes take effect with the next request.
/// </summary>
public class PermissionService(IRoleRepository repository, IIdentityRepository identityRepository)
{
  /// <summary>
  /// Loads the effective permissions of an admin.
  /// </summary>
  /// <param name="userId">Id of the admin.</param>
  /// <returns>The permissions of the admin, empty until an initial or one-time password is changed.</returns>
  public async Task<AdminPermissions> Get(long userId) => await identityRepository.IsActive(userId).ConfigureAwait(false)
    ? await repository.GetPermissions(userId).ConfigureAwait(false)
    : new AdminPermissions([], false);

  /// <summary>
  /// Loads the effective permissions of the admin of the given principal.
  /// </summary>
  /// <param name="user">The authenticated principal.</param>
  /// <returns>The permissions, empty if the principal is no admin.</returns>
  public async Task<AdminPermissions> Get(ClaimsPrincipal user)
  {
    if (!user.HasClaim(OpenIddictConstants.Claims.Role, Roles.Admin)
      || !long.TryParse(user.GetClaim(OpenIddictConstants.Claims.Subject), out var userId))
    {
      return new AdminPermissions([], false);
    }

    return await Get(userId).ConfigureAwait(false);
  }
}
