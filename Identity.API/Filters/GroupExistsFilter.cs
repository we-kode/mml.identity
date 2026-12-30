using Identity.Application.Contracts.ClientGroups;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System;
using System.Threading.Tasks;

namespace Identity.Filters;

/// <summary>
/// Answers with 404, if no group with the <c>id</c> of the request exists.
/// </summary>
public class GroupExistsFilter(IGroupRepository groupRepository) : ActionFilterAttribute
{
  public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
  {
    if (context.ActionArguments["id"] is not Guid id || !await groupRepository.GroupExists(id).ConfigureAwait(false))
    {
      context.Result = new NotFoundResult();
      return;
    }

    await next().ConfigureAwait(false);
  }
}
