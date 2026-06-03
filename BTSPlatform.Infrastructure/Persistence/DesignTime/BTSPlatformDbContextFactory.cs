using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BTSPlatform.Infrastructure.Persistence.DesignTime;

public sealed class BTSPlatformDbContextFactory : IDesignTimeDbContextFactory<BTSPlatformDbContext>
{
    public BTSPlatformDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=5432;Database=btsplatform;Username=bts;Password=bts";

        var optionsBuilder = new DbContextOptionsBuilder<BTSPlatformDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "bts");
        });

        return new BTSPlatformDbContext(optionsBuilder.Options);
    }
}