using Microsoft.AspNetCore.Authorization;
using System.Threading.Tasks;

namespace Identity.Authorization
{
  /// <summary>
  /// Grants a <see cref="PermissionRequirement"/> if the admin currently has one of the required permissions.
  /// </summary>
  public class PermissionHandler(PermissionService permissions) : AuthorizationHandler<PermissionRequirement>
  {
    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
      var granted = await permissions.Get(context.User).ConfigureAwait(false);
      if (granted.HasAny(requirement.AnyOf))
      {
        context.Succeed(requirement);
      }
    }
  }
}
