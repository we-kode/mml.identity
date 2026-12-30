using Identity.Application.Contracts;
using Identity.DBContext;
using Identity.DBContext.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Identity.Infrastructure;

/// <summary>
/// Stores the global settings in the database.
/// </summary>
public class SqlSettingRepository(Func<ApplicationDBContext> contextFactory) : ISettingRepository
{
  public string? Get(string key)
  {
    using var context = contextFactory();
    return context.Settings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefault();
  }

  public async Task Save(string key, string value)
  {
    using var context = contextFactory();
    var setting = await context.Settings.FindAsync(key).ConfigureAwait(false);
    if (setting == null)
    {
      context.Settings.Add(new Setting { Key = key, Value = value });
    }
    else
    {
      setting.Value = value;
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
  }
}
