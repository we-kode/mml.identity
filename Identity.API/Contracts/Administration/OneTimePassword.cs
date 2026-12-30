namespace Identity.Contracts.Administration;

/// <summary>
/// The password of an admin after it was reset. It has to be changed after the next login.
/// </summary>
/// <param name="Password">The one-time password.</param>
public record OneTimePassword(string Password);
