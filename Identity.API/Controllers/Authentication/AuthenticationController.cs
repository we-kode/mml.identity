using Asp.Versioning;
using Identity.Application.Contracts.Administration;
using Identity.Application.IdentityConstants;
using Identity.Application.Services.Administration;
using Identity.Extensions;
using Identity.Services.Authentication;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Identity.Controllers.Authentication;

[Route("/api/v{version:apiVersion}/identity/connect")]
[ApiController]
[ApiVersion("1.0")]
public class AuthenticationController(IIdentityRepository identityRepository, TokenPrincipalService principals, SessionService sessions, LoginThrottle throttle) : Controller
{
  /// <summary>
  /// Handles the authentication attempts of one user
  /// </summary>
  /// <returns>The bearer token on successful signin.</returns>
  /// <response code="400">If a client has to repeat the request with a new nonce.</response>
  /// <response code="401">If authorization fails.</response>
  /// <response code="429">If the login of an admin failed too often.</response>
  [HttpPost("token")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status401Unauthorized)]
  [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
  [Consumes("application/x-www-form-urlencoded")]
  public async Task<IActionResult> Exchange()
  {
    var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException();
    if (request.IsClientCredentialsGrantType())
    {
      var (client, error) = principals.LogInClient(request);
      return error == null ? ToResult(client) : BadRequest(new { error });
    }

    if (request.IsPasswordGrantType())
    {
      return await LogInUser(request).ConfigureAwait(false);
    }

    var principal = request switch
    {
      _ when request.IsRefreshTokenGrantType() => await principals.Refresh((await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal).ConfigureAwait(false),
      _ => null,
    };
    return ToResult(principal);
  }

  private async Task<IActionResult> LogInUser(OpenIddictRequest request)
  {
    var address = HttpContext.Connection.RemoteIpAddress;
    if (throttle.Start(request.Username, address) is { } wait)
    {
      Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
      return StatusCode(StatusCodes.Status429TooManyRequests);
    }

    var principal = await principals.LogInUser(request).ConfigureAwait(false);
    if (principal != null)
    {
      throttle.Succeeded(request.Username, address);
    }

    return ToResult(principal);
  }

  private IActionResult ToResult(ClaimsPrincipal? principal) =>
    principal == null ? Unauthorized() : SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

  /// <summary>
  /// Returns user info
  /// </summary>
  /// <returns><see cref="User"/></returns>
  [HttpGet("userinfo")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> UserInfo()
  {
    if (!User.TryGetUserId(out var userId) || !await identityRepository.UserExists(userId))
    {
      return BadRequest();
    }

    var user = await identityRepository.GetUser(userId).ConfigureAwait(false);
    return Ok(user);
  }

  /// <summary>
  /// Logs out the current user by ending the session of the current request.
  /// </summary>
  /// <returns></returns>
  [HttpPost("logout")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
  public async Task<IActionResult> Logout()
  {
    if (!User.TryGetUserId(out var userId) || !await identityRepository.UserExists(userId))
    {
      return SignOut(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    var sessionId = User.GetAuthorizationId();
    if (string.IsNullOrEmpty(sessionId))
    {
      await sessions.RevokeTokens(userId).ConfigureAwait(false);
    }
    else
    {
      await sessions.RevokeSession(userId, sessionId).ConfigureAwait(false);
    }

    return SignOut(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
  }
}
