using Asp.Versioning;
using Identity.Application.Contracts.Devices;
using Identity.Application.IdentityConstants;
using Identity.Application.IdentityConstants.Devices;
using Identity.Application.Models.Devices;
using Identity.Application.Types.Devices;
using Identity.Contracts.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Validation.AspNetCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Identity.Controllers.Devices;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/identity/internal/[controller]")]
[Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme, Policy = Scopes.IdentityInternal)]
public class ClientInfoController(IClientRepository clientRepository) : ControllerBase
{

  // TODO: only api service can login

  /// <summary>
  /// Loads groups of the client, none until it is approved.
  /// </summary>
  /// <param name="clientId">The client id</param>
  /// <returns>List of group ids.</returns>
  [HttpGet("{clientId}/groups")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public ActionResult<List<Guid>> GetGroups(string clientId)
  {
    return clientRepository.GetApproval(clientId) is { } approval ? Groups(clientId, approval) : NotFound();
  }

  /// <summary>
  /// Loads what the client may access.
  /// </summary>
  /// <param name="clientId">The client id</param>
  /// <response code="404">If the client does not exist.</response>
  [HttpGet("{clientId}")]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public ActionResult<ClientAccessResponse> GetAccess(string clientId)
  {
    return clientRepository.GetApproval(clientId) is { } approval
      ? new ClientAccessResponse(approval.IsApproved, approval.Confirmation == ClientConfirmation.Off, Groups(clientId, approval))
      : NotFound(ClientErrors.NotFound);
  }

  private List<Guid> Groups(string clientId, ClientApproval approval) =>
    approval.IsApproved ? [.. clientRepository.GetClient(clientId).Groups.Select(g => g.Id)] : [];
}
