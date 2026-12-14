using Banderas.Api.Infrastructure.Persistence.DataMigrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Banderas.Api.Infrastructure.Persistence;

// Gives dotnet ef a deterministic path to construct the DbContext for migrations,
// independent of ASPNETCORE_ENVIRONMENT. The hardcoded connection string is intentional —
// this factory is only ever used by design-time tooling, never at runtime.
public sealed class BanderasDbContextFactory : IDesignTimeDbContextFactory<BanderasDbContext>
{
    public BanderasDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<BanderasDbContext> options =
            new DbContextOptionsBuilder<BanderasDbContext>()
                .UseNpgsql(
                    "Host=localhost;Port=5432;Database=featureflags;Username=postgres;Password=postgres"
                )
                // `dotnet ef database update` runs the sync seeding delegate with these options.
                .UseMigrationDataSteps()
                .Options;

        return new BanderasDbContext(options);
    }
}
