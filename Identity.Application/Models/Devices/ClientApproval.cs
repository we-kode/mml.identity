using Identity.Application.Types.Devices;

namespace Identity.Application.Models.Devices;

/// <summary>
/// State of the approval of a registered client.
/// </summary>
/// <param name="IsApproved">Whether an admin approved the client. Until then it receives no data.</param>
/// <param name="Confirmation">How the code has to be confirmed before the approval.</param>
/// <param name="Code">The code shown on the device or null, if none is used.</param>
/// <param name="ShowsCode">Whether the app of the device is able to show the code.</param>
public record ClientApproval(bool IsApproved, ClientConfirmation Confirmation, string? Code, bool ShowsCode);
