using Identity.Application.Contracts;
using System;
using System.Threading.Tasks;

namespace Identity.CLI
{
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
      string password = string.Empty;
      while (true)
      {
        var key = Console.ReadKey(true);
        if (key.Key == ConsoleKey.Enter)
          break;
        password += key.KeyChar;
      }

      if (password.Length < 12)
      {
        WriteError("Password must contain at least 12 characters.");
        return false;
      }

      Console.WriteLine("Repeat user password:");
      string password2 = string.Empty;
      while (true)
      {
        var key = Console.ReadKey(true);
        if (key.Key == ConsoleKey.Enter)
          break;
        password2 += key.KeyChar;
      }

      if (password != password2)
      {
        WriteError("Passwords do not match.");
        return false;
      }

      var user = await identiytRepository.CreateNewUser(userName, password).ConfigureAwait(false);
      await identiytRepository.UpdateUserPassword(user.Id, password, password).ConfigureAwait(false);
      await roleRepository.EnsureSuperadmin().ConfigureAwait(false);
      await roleRepository.SetUserRoles(user.Id, [await roleRepository.GetSuperadminRoleId().ConfigureAwait(false)]).ConfigureAwait(false);
      Console.WriteLine($"User {userName} created.");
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

    private static void WriteError(string message)
    {
      Console.ForegroundColor = ConsoleColor.Red;
      Console.WriteLine(message);
      Console.ResetColor();
    }
  }
}
