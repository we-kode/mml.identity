using Asp.Versioning;
using Identity.Application.IdentityConstants;
using Identity.Application.Models.Devices;
using Identity.Application.Services.Devices;
using Identity.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace Identity.Controllers.Devices;

/// <summary>
/// Endpoints for the global settings of the registration of devices.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/identity/settings/registration")]
public class RegistrationSettingsController(ClientApplicationService service) : ControllerBase
{
  /// <summary>
  /// Loads the settings.
  /// </summary>
  [HttpGet]
  [RequirePermission(Permissions.Settings.Registration, Permissions.Clients.Register)]
  public RegistrationSettings Get() => service.GetSettings();

  /// <summary>
  /// Stores the settings. They apply to devices, which register afterwards.
  /// </summary>
  /// <param name="settings">The settings.</param>
  /// <response code="400">If a value is unknown.</response>
  [HttpPut]
  [RequirePermission(Permissions.Settings.Registration)]
  public async Task<IActionResult> Save([FromBody] RegistrationSettings settings)
  {
    if (!Enum.IsDefined(settings.Confirmation))
    {
      return BadRequest();
    }

    await service.SaveSettings(settings).ConfigureAwait(false);
    return NoContent();
  }
}
