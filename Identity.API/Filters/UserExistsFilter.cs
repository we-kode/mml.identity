using Identity.Application.Contracts.Administration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Threading.Tasks;

namespace Identity.Filters;

/// <summary>
/// Answers with 404, if no admin with the <c>id</c> of the request exists.
/// </summary>
public class UserExistsFilter(IIdentityRepository identityRepository) : ActionFilterAttribute
{
  public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
  {
    if (context.ActionArguments["id"] is not long id || !await identityRepository.UserExists(id).ConfigureAwait(false))
    {
      context.Result = new NotFoundResult();
      return;
    }

    await next().ConfigureAwait(false);
  }
}
