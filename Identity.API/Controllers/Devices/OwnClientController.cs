using Asp.Versioning;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Application.Utils;
using Identity.Contracts.Devices;
using Identity.Extensions;
using Identity.Filters;
using Identity.Services.Authentication;
using Identity.Sockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Threading.Tasks;

namespace Identity.Controllers.Devices;

/// <summary>
/// Endpoints, which clients use for their own registration.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/identity/Client")]
public class OwnClientController(
  IClientRepository clientRepository,
  IClientDataRepository dataRepository,
  ClientApplicationService service,
  RegistrationTokens registrationTokens,
  OnlineClients onlineClients,
  TokenNonces nonces,
  ConnectionSigner signer,
  IConfiguration configuration) : ControllerBase
{
  /// <summary>
  /// Returns the personal data the server stores about the current authenticated client.
  /// </summary>
  /// <response code="404">If the client does not exist anymore.</response>
  /// <response code="429">If the client requested its data too often.</response>
  [HttpGet("data")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  [EnableRateLimiting(RateLimits.ClientData)]
  [ProducesResponseType(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
  public ActionResult<ClientData> Data()
  {
    var data = dataRepository.GetClientData(User.GetClientId());
    return data == null ? NotFound() : data;
  }

  /// <summary>
  /// Stores the answer of the current authenticated client to the privacy consent. An answer equal to the latest one is not stored again.
  /// </summary>
  /// <param name="request">The answer of the client.</param>
  /// <response code="400">If the answer is incomplete.</response>
  /// <response code="404">If the client does not exist anymore.</response>
  /// <response code="429">If the client sent its answer too often.</response>
  [HttpPost("consent")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  [EnableRateLimiting(RateLimits.ClientConsent)]
  [ProducesResponseType(StatusCodes.Status204NoContent)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
  public async Task<IActionResult> Consent([FromBody] ConsentRequest request)
  {
    return await dataRepository.SaveConsent(User.GetClientId(), request.ToConsent(DateTime.UtcNow)) ? NoContent() : NotFound();
  }

  /// <summary>
  /// Returns whether the current authenticated client is a registered client, the server name clients should connect to, if configured,
  /// the key, with which the server signs its connection settings, and whether an admin approved the client.
  /// </summary>
  [HttpGet()]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public IActionResult ClientRegistered()
  {
    var approval = clientRepository.GetApproval(User.GetClientId());
    return new JsonResult(new
    {
      Registered = approval != null,
      Approved = approval?.IsApproved,
      ConfirmationCode = approval?.Code,
      ServerName = configuration.GetServerName(),
      ConnectionKey = signer.PublicKey
    });
  }

  /// <summary>
  /// Returns a nonce, which a client signs with its next token request.
  /// </summary>
  [HttpGet("nonce")]
  [AllowAnonymous]
  [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
  public IActionResult Nonce()
  {
    return new JsonResult(new { Nonce = nonces.Create() });
  }

  /// <summary>
  /// Deletes the registration of the current authenticated client.
  /// </summary>
  [HttpPost("removeRegistration")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public async Task<IActionResult> RemoveRegistration()
  {
    await clientRepository.DeleteClient(User.GetClientId(), byClient: true);
    return Ok();
  }

  /// <summary>
  /// Marks the current authenticated client as online for <see cref="OnlineClients.Timeout"/>. Nothing is stored in the database.
  /// </summary>
  /// <param name="request">Whether the client is playing something.</param>
  [HttpPost("heartbeat")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public IActionResult Heartbeat([FromBody] HeartbeatRequest request)
  {
    var clientId = User.GetClientId();
    if (string.IsNullOrEmpty(clientId))
    {
      return Forbid();
    }

    onlineClients.Seen(clientId, request.Listening, DateTime.UtcNow);
    return NoContent();
  }

  /// <summary>
  /// Marks the current authenticated client as offline.
  /// </summary>
  [HttpDelete("heartbeat")]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public IActionResult EndHeartbeat()
  {
    onlineClients.Remove(User.GetClientId());
    return NoContent();
  }

  /// <summary>
  /// Registers a new client
  /// </summary>
  /// <returns>The new application client</returns>
  /// <response code="400">If update fails or information are invalid.</response>
  /// <response code="403">If invalid token is provided.</response>
  /// <response code="HttpStatusCodes.BusinessError">If client creation failed.</response>
  [HttpPost("register/{regToken}")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status403Forbidden)]
  [ProducesResponseType(HttpStatusCodes.BusinessError)]
  [AllowAnonymous]
  [ServiceFilter(typeof(TokenRegistrationFilter))]
  public async Task<ActionResult<ApplicationClient>> Register([FromBody] RegisterClientRequest request, string regToken, [FromQuery] string? conId)
  {
    if (!ClientSignature.IsPublicKey(request.Base64PublicKey))
    {
      return BadRequest();
    }

    var client = await service.CreateClient(request.Base64PublicKey, request.DisplayName, request.DeviceIdentifier, request.ShowsCode).ConfigureAwait(false);
    if (client == null)
    {
      return StatusCode(HttpStatusCodes.BusinessError, "CLIENT_CREATION_FAILED");
    }

    await registrationTokens.NotifyRegistered(conId!, client.ClientId).ConfigureAwait(false);
    return client;
  }
}
