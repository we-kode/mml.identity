using Asp.Versioning;
using Identity.Application.Contracts.Administration;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.Services.Administration;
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
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Identity.Controllers.Authentication
{
  [Route("/api/v{version:apiVersion}/identity/connect")]
  [ApiController]
  [ApiVersion("1.0")]
  public class AuthenticationController(IIdentityRepository identityRepository, IClientRepository clientRepository, ApplicationService applicationService) : Controller
  {

    /// <summary>
    /// Handles the authentication attempts of one user
    /// </summary>
    /// <returns>The bearer token on successful signin.</returns>
    /// <response code="401">If authorization fails.</response>
    [HttpPost("token")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Exchange()
    {
      var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException();
      if (request.IsPasswordGrantType())
      {
        if (string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
          return Unauthorized();
        }

        // login user and return token
        if (!await identityRepository.Validate(request.Username, request.Password))
        {
          return Unauthorized();
        }

        var user = await identityRepository.GetUser(request.Username).ConfigureAwait(false);

        var identity = new ClaimsIdentity(
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            Claims.Name,
            Claims.Role);

        identity.SetClaim(Claims.Subject, user.Id.ToString());
        identity.SetClaim(Claims.Name, user.Name);
        if (user.IsAdmin)
        {
          identity.SetClaim(Claims.Role, Roles.Admin);
        }
        var claimsPrincipal = new ClaimsPrincipal(identity);
        claimsPrincipal.SetScopes(request.GetScopes());
        claimsPrincipal.SetResources($"{Application.IdentityConstants.Scopes.MediaService}/{Env.INSTANCE.ToLower()}", $"{Application.IdentityConstants.Scopes.IdentityService}/{Env.INSTANCE.ToLower()}");
        claimsPrincipal.SetDestinations(static claim => claim.Type switch
        {
          // Allow the "name" claim to be stored in both the access and identity tokens
          // when the "profile" scope was granted (by calling principal.SetScopes(...)).
          Claims.Name when claim.Subject!.HasScope(OpenIddictConstants.Scopes.Profile)
              => [Destinations.AccessToken, Destinations.IdentityToken],

          // Otherwise, only store the claim in the access tokens.
          _ => [Destinations.AccessToken]
        });

        var sessionId = await applicationService.CreateSession(claimsPrincipal, request.ClientId, (string?)request.GetParameter(ApplicationService.DeviceInfo)).ConfigureAwait(false);
        if (sessionId != null)
        {
          claimsPrincipal.SetAuthorizationId(sessionId);
        }

        return SignIn(claimsPrincipal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
      }

      if (request.IsRefreshTokenGrantType())
      {
        // return refreshed token, if refresh token is valid. else unauthorized
        var principal = (await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal
                ?? throw new InvalidOperationException();
        var userId = principal.GetClaim(Claims.Subject)
                ?? throw new InvalidOperationException();

        if (!await identityRepository.UserExists(long.Parse(userId)).ConfigureAwait(false))
        {
          return Unauthorized();
        }

        if (!await identityRepository.IsActive(long.Parse(userId)).ConfigureAwait(false))
        {
          return Unauthorized();
        }

        // Returning a SignInResult will ask OpenIddict to issue the appropriate access/identity tokens.
        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
      }

      if (request.IsClientCredentialsGrantType())
      {
        var client = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, null, Claims.Role);
        client.SetClaim(Claims.Subject, request.ClientId!);

        if (!clientRepository.IsApiClient(request.ClientId!, request.ClientSecret ?? string.Empty))
        {
          if (string.IsNullOrEmpty(request.CodeChallenge))
          {
            return Unauthorized();
          }

          // check if signature is valid with public key saved for client id
          var pubKeyStringB64 = clientRepository.GetPublicKey(request.ClientId!);
          if (string.IsNullOrEmpty(pubKeyStringB64))
          {
            return Unauthorized();
          }

          /*
           * signature must be made over the following string to be marked as valid
           * { "clientId" : "<id of client>", "clientSecret" : "<secret of client>", "grant_type" : "client_credentials" }
           */
          var content = $"{{\"grant_type\":\"client_credentials\",\"client_id\":\"{request.ClientId}\",\"client_secret\":\"{request.ClientSecret}\"}}";
          if (!IsValidSignature(content, request.CodeChallenge, pubKeyStringB64))
          {
            return Unauthorized();
          }
        }

        client.SetClaim(Claims.Role, Roles.Client);

        var claimsPrincipal = new ClaimsPrincipal(client);
        claimsPrincipal.SetScopes(request.GetScopes());
        claimsPrincipal.SetResources($"{Application.IdentityConstants.Scopes.MediaService}/{Env.INSTANCE.ToLower()}", $"{Application.IdentityConstants.Scopes.IdentityService}/{Env.INSTANCE.ToLower()}");
        claimsPrincipal.SetDestinations(static claim => claim.Type switch
        {
          // Allow the "name" claim to be stored in both the access and identity tokens
          // when the "profile" scope was granted (by calling principal.SetScopes(...)).
          Claims.Name when claim.Subject!.HasScope(OpenIddictConstants.Scopes.Profile)
              => [Destinations.AccessToken, Destinations.IdentityToken],

          // Otherwise, only store the claim in the access tokens.
          _ => [Destinations.AccessToken]
        });

        clientRepository.UpdateTokenRequestDate(request.ClientId!);
        return SignIn(claimsPrincipal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
      }

      return Unauthorized();
    }

    private static bool IsValidSignature(string content, string signature, string publicKey)
    {
      try
      {
        using var rsa = RSA.Create();
        rsa.ImportRSAPublicKey(Convert.FromBase64String(publicKey), out int _);
        return rsa.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(signature), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1);
      }
      catch (FormatException)
      {
        return false;
      }
    }

    /// <summary>
    /// Returns user info
    /// </summary>
    /// <returns><see cref="User"/></returns>
    [HttpGet("userinfo")]
    [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Admin)]
    public async Task<IActionResult> UserInfo()
    {
      var userIdClaim = HttpContext.User.GetClaim(Claims.Subject);
      if (!long.TryParse(userIdClaim, out var userId) || !await identityRepository.UserExists(userId))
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
      var userIdClaim = HttpContext.User.GetClaim(Claims.Subject);
      if (!long.TryParse(userIdClaim, out var userId) || !await identityRepository.UserExists(userId))
      {
        return SignOut(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
      }

      var sessionId = HttpContext.User.GetAuthorizationId();
      if (string.IsNullOrEmpty(sessionId))
      {
        await applicationService.RevokeTokens(userId).ConfigureAwait(false);
      }
      else
      {
        await applicationService.RevokeSession(userId, sessionId).ConfigureAwait(false);
      }

      return SignOut(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
  }
}
