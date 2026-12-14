using Banderas.Api.Features.HealthAnalysis;
using Banderas.Api.Infrastructure.Http;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Infrastructure.Persistence.DataMigrations;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Banderas.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Testcontainers.PostgreSql;

namespace Banderas.Tests.Integration.Fixtures;

public sealed class BanderasApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16").Build();

    private static readonly WebApplicationFactoryClientOptions FactoryClientOptions = new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    };

    /// <summary>
    /// An Admin client whose analyzer always throws <paramref name="exception"/>, by default an
    /// <see cref="AiAnalysisUnavailableException"/>; <paramref name="logs"/>, if given, records the logs.
    /// </summary>
    public HttpClient CreateClientWithThrowingAiFlagAnalyzer(
        ILoggerProvider? logs = null,
        Exception? exception = null
    ) =>
        WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IAiFlagAnalyzer>();
                    services.AddSingleton<IAiFlagAnalyzer>(
                        new ThrowingAiFlagAnalyzer(
                            exception
                                ?? new AiAnalysisUnavailableException(
                                    "Stub: AI analysis unavailable."
                                )
                        )
                    );
                    if (logs is not null)
                    {
                        services.AddSingleton(logs);
                    }
                })
            )
            .CreateClient(FactoryClientOptions)
            .AsAdmin();

    /// <summary>
    /// A host whose database can't be reached (nothing listens on the port), for the readiness probe. The
    /// connection fails fast, so the probe answers in well under its timeout.
    /// </summary>
    public WebApplicationFactory<Program> WithUnreachableDatabase() =>
        WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<BanderasDbContext>>();
                services.RemoveAll<BanderasDbContext>();
                services.AddDbContext<BanderasDbContext>(options =>
                    options.UseNpgsql(
                        "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2"
                    )
                );
            })
        );

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseTestAuthentication();

        builder.ConfigureAppConfiguration(config =>
        {
            config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Azure:KeyVaultUri"] = "" }.Concat(
                    UnreachableBudgets()
                )
            );
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<BanderasDbContext>>();
            services.RemoveAll<BanderasDbContext>();

            services.AddDbContext<BanderasDbContext>(options =>
                options.UseNpgsql(_postgres.GetConnectionString()).UseMigrationDataSteps()
            );

            // Semantic Kernel and Azure OpenAI are not registered in Testing.
            // Provide a deterministic stub so integration tests don't hit Azure.
            services.AddScoped<IAiFlagAnalyzer, StubAiFlagAnalyzer>();
        });
    }

    /// <summary>
    /// Every test shares this host, one test user and (with no remote address) one client IP: budgets no test run
    /// reaches. <c>RateLimitTests</c> starts hosts with small ones.
    /// </summary>
    private static IEnumerable<KeyValuePair<string, string?>> UnreachableBudgets() =>
        Enum.GetNames<RateLimitCategory>()
            .Select(category => new KeyValuePair<string, string?>(
                $"RateLimits:{category}:TokenLimit",
                "1000000"
            ));

    private sealed class StubAiFlagAnalyzer : IAiFlagAnalyzer
    {
        public Task<ProjectHealthAnalysisResponse> AnalyzeProjectAsync(
            IReadOnlyList<FlagHealthInput> flags,
            int stalenessThresholdDays,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                new ProjectHealthAnalysisResponse
                {
                    Summary = $"{flags.Count} flag(s) analyzed.",
                    Flags =
                    [
                        .. flags.Select(f => new ProjectFlagAssessment
                        {
                            Key = f.Key,
                            Status = "Healthy",
                            Reason = "Stub assessment.",
                            Recommendation = "No action required.",
                        }),
                    ],
                    AnalyzedAt = DateTimeOffset.UtcNow,
                    StalenessThresholdDays = stalenessThresholdDays,
                }
            );
    }

    private sealed class ThrowingAiFlagAnalyzer(Exception exception) : IAiFlagAnalyzer
    {
        public Task<ProjectHealthAnalysisResponse> AnalyzeProjectAsync(
            IReadOnlyList<FlagHealthInput> flags,
            int stalenessThresholdDays,
            CancellationToken cancellationToken = default
        ) => throw exception;
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _ = base.CreateClient(FactoryClientOptions);

        using IServiceScope scope = Services.CreateScope();
        BanderasDbContext dbContext = scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
        await dbContext.Database.MigrateAsync();

        DatabaseSeeder seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
        await seeder.SeedAsync(reset: false);
    }

    public new async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}
