using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CineRush.Infrastructure.Persistence;

/// <summary>
/// Enables 'dotnet ef migrations' at design time without booting the full web application.
/// </summary>
public sealed class CineRushDbContextFactory : IDesignTimeDbContextFactory<CineRushDbContext>
{
    public CineRushDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=cinerush;Username=cinerush;Password=cinerush_dev_password";

        var optionsBuilder = new DbContextOptionsBuilder<CineRushDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(CineRushDbContext).Assembly.FullName);
        });

        return new CineRushDbContext(optionsBuilder.Options);
    }
}
