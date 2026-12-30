using Asp.Versioning;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Administration;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Application.Utils;
using Identity.Authorization;
using Identity.Contracts.Devices;
using Identity.Extensions;
using Identity.Filters;
using Identity.Sockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Identity.Controllers.Devices;

[ApiController]
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/identity/[controller]")]
public class ClientController(IClientRepository clientRepository,
  RegistrationTokens registrationTokens,
  ClientApplicationService service,
  OnlineClients onlineClients,
  IConfiguration configuration,
  PermissionService permissionService) : ControllerBase
{

  /// <summary>
  /// Loads a list of existing clients.
  /// </summary>
  /// <param name="filter">Filter request to filter the list of clients</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Clients"/></returns>
  [Obsolete("Use POST method instead.")]
  [HttpGet("list")]
  [RequirePermission(Permissions.Clients.View, Permissions.Statistics.View)]
  public Clients List([FromQuery] string? filter, [FromQuery] int skip = Application.IdentityConstants.List.Skip, [FromQuery] int take = Application.IdentityConstants.List.Take)
  {
    return clientRepository.ListClients(new TagFilter(), filter, skip, take);
  }

  /// <summary>
  /// Loads a list of existing clients.
  /// </summary>
  /// <param name="tagFilter"><see cref="TagFilter"/> to be used to filter clients.</param>
  /// <param name="filter">Filter request to filter the list of clients</param>
  /// <param name="skip">Offset of the list</param>
  /// <param name="take">Size of chunk to be loaded</param>
  /// <returns><see cref="Clients"/></returns>
  [HttpPost("list")]
  [RequirePermission(Permissions.Clients.View, Permissions.Statistics.View)]
  public Clients List([FromBody] TagFilter tagFilter, [FromQuery] string? filter, [FromQuery] int skip = Application.IdentityConstants.List.Skip, [FromQuery] int take = Application.IdentityConstants.List.Take)
  {
    return clientRepository.ListClients(tagFilter, filter, skip, take);
  }

  /// <summary>
  /// Deletes a list of existing clients.
  /// </summary>
  /// <param name="ids">ids of the clients to be removed.</param>
  [HttpPost("deleteList")]
  [RequirePermission(Permissions.Clients.Delete)]
  public async Task<IActionResult> DeleteList([FromBody] IList<string> ids)
  {
    foreach (var id in ids)
    {
      await clientRepository.DeleteClient(id);
    }

    return Ok();
  }

  /// <summary>
  /// Assigns clients to groups.
  /// </summary>
  /// <param name="ids">ids of the clients to be assigned.</param>
  [HttpPost("assign")]
  [RequirePermission(Permissions.Clients.AssignGroups)]
  public IActionResult Assign([FromBody] AssignmentRequest request)
  {
    clientRepository.Assign(request.Items, request.InitGroups, request.Groups);
    return Ok();
  }

  /// <summary>
  /// Loads selected groups
  /// </summary>
  /// <param name="ids">ids of the clients to load groups from.</param>
  [HttpPost("assignedGroups")]
  [RequirePermission(Permissions.Clients.AssignGroups, Permissions.Clients.View)]
  public Groups AssignedGroups([FromBody] List<string> clients)
  {
    return clientRepository.GetAssignedGroups(clients);
  }

  /// <summary>
  /// Deletes one existing client.
  /// </summary>
  /// <param name="id">id of the client to be removed.</param>
  [HttpDelete("{id}")]
  [RequirePermission(Permissions.Clients.Delete)]
  public async Task<IActionResult> Delete(string id)
  {
    await clientRepository.DeleteClient(id);
    return Ok();
  }

  /// <summary>
  /// Loads one existing client.
  /// </summary>
  /// <param name="id">id of the client to be loaded.</param>
  /// <returns><see cref="User"/> of given id</returns>
  /// <response code="404">If client does not exist.</response>
  [HttpGet("{id:Guid}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [RequirePermission(Permissions.Clients.View, Permissions.Clients.Edit, Permissions.Clients.AssignGroups)]
  public ActionResult<Client> Get(Guid id)
  {
    if (!clientRepository.ClientExists(id.ToString()))
    {
      return NotFound();
    }

    return clientRepository.GetClient(id.ToString());
  }

  /// <summary>
  /// Changes client display name.
  /// </summary>
  /// <param name="request">New Userinformation to store.</param>
  /// <response code="404">If user does not exists.</response>
  [HttpPost()]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [RequirePermission(Permissions.Clients.Edit, Permissions.Clients.AssignGroups)]
  public async Task<IActionResult> Post([FromBody] ClientUpdateRequest request)
  {
    var actor = await permissionService.Get(User).ConfigureAwait(false);
    var client = new Client(request.ClientId.ToString(), request.DisplayName, request.DeviceIdentifier, request.Groups);
    return (await service.Update(actor, client).ConfigureAwait(false)).ToActionResult();
  }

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
    var data = clientRepository.GetClientData(User.GetClientId());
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
    return await clientRepository.SaveConsent(User.GetClientId(), request.ToConsent(DateTime.UtcNow)) ? NoContent() : NotFound();
  }

  /// <summary>
  /// Returns the statistics of the registered clients for the given range of UTC days.
  /// </summary>
  /// <param name="from">First day of the range.</param>
  /// <param name="to">Last day of the range.</param>
  /// <response code="400">If the range is invalid or longer than <see cref="ClientStatisticsLimits.MaxDays"/> days.</response>
  [HttpGet("statistics")]
  [RequirePermission(Permissions.Clients.Statistics)]
  [ProducesResponseType(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  public ActionResult<ClientStatistics> Statistics([FromQuery] DateOnly from, [FromQuery] DateOnly to)
  {
    if (from > to || to.DayNumber - from.DayNumber >= ClientStatisticsLimits.MaxDays)
    {
      return BadRequest();
    }

    return clientRepository.GetStatistics(from, to, DateTime.UtcNow);
  }

  /// <summary>
  /// Returns server connection settings for a client including the server name clients should connect to, if configured.
  /// </summary>
  [HttpGet("connection_settings")]
  [RequirePermission(Permissions.Clients.Register)]
  public IActionResult GetConnectionSettings()
  {
    return new JsonResult(new
    {
      ApiKey = configuration.GetValue("APP_KEY", string.Empty),
      ServerName = configuration.GetServerName()
    });
  }

  /// <summary>
  /// Returns whether the current authenticated client is a registered client and the server name clients should connect to, if configured.
  /// </summary>
  [HttpGet()]
  [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Roles.Client)]
  public IActionResult ClientRegistered()
  {
    return new JsonResult(new
    {
      Registered = clientRepository.ClientExists(User.GetClientId()),
      ServerName = configuration.GetServerName()
    });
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

    var client = await service.CreateClient(request.Base64PublicKey, request.DisplayName, request.DeviceIdentifier).ConfigureAwait(false);
    if (client == null)
    {
      return StatusCode(HttpStatusCodes.BusinessError, "CLIENT_CREATION_FAILED");
    }

    await registrationTokens.NotifyRegistered(conId!, client.ClientId).ConfigureAwait(false);
    return client;
  }
}
