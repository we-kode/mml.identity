using Asp.Versioning;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Administration;
using Identity.Application.Models.ClientGroups;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Authorization;
using Identity.Contracts.Devices;
using Identity.Extensions;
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
public class ClientController(
  IClientRepository clientRepository,
  IClientStatisticsRepository statisticsRepository,
  ClientApplicationService service,
  IConfiguration configuration,
  ConnectionSigner signer,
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
  /// Confirms the code of a waiting client, so it can be approved.
  /// </summary>
  /// <param name="id">Id of the client.</param>
  /// <param name="request">The code or its replacement.</param>
  /// <response code="400">If the code is wrong.</response>
  /// <response code="404">If the client does not exist.</response>
  /// <response code="409">If the code is missing or the client was deleted after too many wrong codes.</response>
  [HttpPost("{id:Guid}/confirm")]
  [ProducesResponseType(StatusCodes.Status400BadRequest)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  [ProducesResponseType(StatusCodes.Status409Conflict)]
  [RequirePermission(Permissions.Clients.Register)]
  public async Task<IActionResult> Confirm(Guid id, [FromBody] ConfirmClientRequest request) =>
    (await service.Confirm(id.ToString(), request.Code, request.WithoutCode).ConfigureAwait(false)).ToActionResult();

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

    return statisticsRepository.GetStatistics(from, to, DateTime.UtcNow);
  }

  /// <summary>
  /// Returns server connection settings for a client including the server name clients should connect to, if configured.
  /// The settings are signed, so registered devices recognize them.
  /// </summary>
  /// <param name="serverName">The server name the admin uses, which is signed, if none is configured.</param>
  [HttpGet("connection_settings")]
  [RequirePermission(Permissions.Clients.Register)]
  public IActionResult GetConnectionSettings([FromQuery] string? serverName = null)
  {
    var appKey = configuration.GetValue("APP_KEY", string.Empty)!;
    var configured = configuration.GetServerName();
    var signed = configured ?? serverName;
    return new JsonResult(new
    {
      ApiKey = appKey,
      ServerName = configured,
      Signature = string.IsNullOrEmpty(signed) ? null : signer.Sign(signed, appKey)
    });
  }
}
