using Identity.Application.Contracts.Administration;
using Identity.Application.Contracts.Devices;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Identity.CLI;

/// <summary>
/// Functions to create one admin user
/// </summary>
public class AdminUser(IIdentityRepository identiytRepository, IClientRepository clientRepository, IRoleRepository roleRepository)
{

  /// <summary>
  /// Creates one admin user with the superadmin role
  /// </summary>
  /// <returns>True, if user created successfully</returns>
  public async Task<bool> CreateUser()
  {
    Console.WriteLine("Enter username of admin:");
    string? userName;
    while (string.IsNullOrEmpty(userName = Console.ReadLine()))
    {
      Console.WriteLine("Username can not be empty. Please username:");
    }

    if (await identiytRepository.UserExists(userName).ConfigureAwait(false))
    {
      WriteError("User already exists. Start again.");
      return false;
    }

    Console.WriteLine("Enter user password:");
    var password = ReadPassword();

    if (password.Length < 12)
    {
      WriteError("Password must contain at least 12 characters.");
      return false;
    }

    Console.WriteLine("Repeat user password:");
    var password2 = ReadPassword();

    if (password != password2)
    {
      WriteError("Passwords do not match.");
      return false;
    }

    await SaveUser(userName, password).ConfigureAwait(false);
    return true;
  }

  /// <summary>
  /// Creates one admin user with the superadmin role without prompts
  /// </summary>
  /// <param name="input">Contains the username in the first and the password in the second line</param>
  /// <returns>True, if user created successfully</returns>
  public async Task<bool> CreateUser(TextReader input)
  {
    var userName = await input.ReadLineAsync().ConfigureAwait(false);
    var password = await input.ReadLineAsync().ConfigureAwait(false);

    if (string.IsNullOrWhiteSpace(userName))
    {
      WriteError("Username can not be empty.");
      return false;
    }

    if (password is null || password.Length < 12)
    {
      WriteError("Password must contain at least 12 characters.");
      return false;
    }

    if (await identiytRepository.UserExists(userName).ConfigureAwait(false))
    {
      WriteError("User already exists.");
      return false;
    }

    await SaveUser(userName, password).ConfigureAwait(false);
    return true;
  }

  /// <summary>
  /// Cretaes admin app if no one exists
  /// </summary>
  public async Task CreateAdminApp()
  {
    if (clientRepository.AdminAppExists())
    {
      Console.WriteLine("Admin app exists already skipping.");
      return;
    }

    var clientId = await clientRepository.CreateAdminApp().ConfigureAwait(false);
    Console.WriteLine("Admin app created. Please copy id into the client application.");
    Console.WriteLine(clientId);
  }

  private async Task SaveUser(string userName, string password)
  {
    var user = await identiytRepository.CreateNewUser(userName, password).ConfigureAwait(false);
    await identiytRepository.UpdateUserPassword(user.Id, password, password).ConfigureAwait(false);
    await roleRepository.EnsureSuperadmin().ConfigureAwait(false);
    await roleRepository.SetUserRoles(user.Id, [await roleRepository.GetSuperadminRoleId().ConfigureAwait(false)]).ConfigureAwait(false);
    Console.WriteLine($"User {userName} created.");
  }

  private static string ReadPassword()
  {
    var password = string.Empty;
    ConsoleKeyInfo key;
    while ((key = Console.ReadKey(true)).Key != ConsoleKey.Enter)
    {
      if (key.Key == ConsoleKey.Backspace)
      {
        password = password.Length > 0 ? password[..^1] : password;
      }
      else if (!char.IsControl(key.KeyChar))
      {
        password += key.KeyChar;
      }
    }

    return password;
  }

  private static void WriteError(string message)
  {
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine(message);
    Console.ResetColor();
  }
}
