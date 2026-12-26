using Identity.DBContext.Extensions;
using Identity.DBContext.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Identity.DBContext
{
  public class ApplicationDBContext(DbContextOptions<ApplicationDBContext> options) : IdentityDbContext<IdentityUser<long>, IdentityRole<long>, long>(options)
  {
    public DbSet<OpenIddictClientApplication> Applications => Set<OpenIddictClientApplication>();

    public DbSet<OpenIddictClientAuthorization> Authorizations => Set<OpenIddictClientAuthorization>();

    public DbSet<OpenIddictClientToken> Tokens => Set<OpenIddictClientToken>();

    public DbSet<Group> Groups => Set<Group>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ClientActivity> ClientActivities => Set<ClientActivity>();

    public DbSet<ClientConsent> ClientConsents => Set<ClientConsent>();

    public DbSet<AdminSetting> AdminSettings => Set<AdminSetting>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
      modelBuilder.HasDefaultSchema("public");
      base.OnModelCreating(modelBuilder);

      modelBuilder.Entity<IdentityPasskeyData>().HasNoKey();
      modelBuilder.Entity<ClientActivity>().HasIndex(a => a.Day);
      modelBuilder.Entity<ClientActivity>().HasIndex(a => new { a.Kind, a.Day });
      modelBuilder.Entity<ClientConsent>().HasOne(c => c.Application).WithMany().HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Cascade);
      modelBuilder.Entity<AdminSetting>().HasOne(s => s.User).WithOne().HasForeignKey<AdminSetting>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);

      modelBuilder.UseOpenIddict<OpenIddictClientApplication, OpenIddictClientAuthorization, OpenIddictClientScope, OpenIddictClientToken, string>();

      foreach (var entity in modelBuilder.Model.GetEntityTypes())
      {
        var currentTableName = modelBuilder.Entity(entity.Name).Metadata.GetDefaultTableName();
        if (currentTableName!.Contains('<'))
        {
          currentTableName = currentTableName.Split('<')[0];
        }
        modelBuilder.Entity(entity.Name).ToTable(currentTableName.ToUnderscoreCase());
      }
    }
  }
}
