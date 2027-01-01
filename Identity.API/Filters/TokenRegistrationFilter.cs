using Identity.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Threading.Tasks;

namespace Identity.Filters;

// Validates the registration token for client registration
public class TokenRegistrationFilter(RegistrationTokens tokens) : ActionFilterAttribute
{
  public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
  {
    // get the connection id of the exiting token. Needed to inform admin for a valid client registration
    var token = (string?)context.ActionArguments["regToken"];
    var connectionId = string.IsNullOrEmpty(token) ? null : await tokens.Redeem(token).ConfigureAwait(false);
    if (string.IsNullOrEmpty(connectionId))
    {
      context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
      return;
    }

    // replaces a connection id sent by the client
    context.ActionArguments["conId"] = connectionId;
    await next().ConfigureAwait(false);
  }
}
