using Banderas.Api.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Banderas.Api.Infrastructure.Persistence;

public static class PersistenceSetup
{
    /// <summary>
    /// Registers <see cref="BanderasDbContext"/> on Postgres, the repositories and <see cref="DatabaseSeeder"/>.
    /// </summary>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddDbContext<BanderasDbContext>(options =>
            options
                .UseNpgsql(configuration.GetConnectionString("DefaultConnection"))
                .UseDefaultProjectSeeding()
        );

        services.AddScoped<ProjectRepository>();
        services.AddScoped<FlagDefinitionRepository>();
        services.AddScoped<DatabaseSeeder>();

        return services;
    }
}
