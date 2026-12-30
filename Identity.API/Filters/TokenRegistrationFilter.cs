using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Distributed;
using System.Threading.Tasks;

namespace Identity.Filters
{
  // Validates the registration token for client registration
  public class TokenRegistrationFilter(IDistributedCache cache) : ActionFilterAttribute
  {
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
      // get the connection id of the exiting token. Needed to inform admin for a valid client registration
      var token = (string?)context.ActionArguments["regToken"];
      var connectionId = string.IsNullOrEmpty(token) ? null : await cache.GetStringAsync(token).ConfigureAwait(false);
      if (string.IsNullOrEmpty(connectionId))
      {
        context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        return;
      }

      // replaces a connection id sent by the client
      context.ActionArguments["conId"] = connectionId;
      await cache.RemoveAsync(token!).ConfigureAwait(false);
      await next().ConfigureAwait(false);
    }
  }
}
