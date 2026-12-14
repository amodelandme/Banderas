using Banderas.Api.Infrastructure.Http;
using Banderas.Api.Infrastructure.Persistence.DataMigrations;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Banderas.Api.Infrastructure.Persistence;

public static class PersistenceSetup
{
    /// <summary>
    /// Registers <see cref="BanderasDbContext"/> on Postgres, the repositories, <see cref="DatabaseSeeder"/>
    /// and the database's readiness check.
    /// </summary>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddDbContext<BanderasDbContext>(options =>
            options
                .UseNpgsql(configuration.GetConnectionString("DefaultConnection"))
                .UseMigrationDataSteps()
        );

        services.AddScoped<ProjectRepository>();
        services.AddScoped<FlagDefinitionRepository>();
        services.AddScoped<AuditRepository>();
        services.AddScoped<SdkKeyRepository>();
        services.AddScoped<DatabaseSeeder>();

        services
            .AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("postgres", tags: [HealthProbes.ReadyTag]);

        return services;
    }
}
