using System.Net;
using System.Net.Http.Json;
using Banderas.Api.Features.Flags;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Banderas.Tests.Integration.Features.HealthAnalysis;

[Trait("Category", "Integration")]
public sealed class AiStartupResilienceTests
    : IClassFixture<AiStartupResilienceTests.MissingAzureOpenAiEndpointFactory>
{
    private const string ProjectKey = "resilience";

    private readonly HttpClient _client;

    public AiStartupResilienceTests(MissingAzureOpenAiEndpointFactory factory)
    {
        _client = factory
            .CreateClient(
                new WebApplicationFactoryClientOptions
                {
                    BaseAddress = new Uri("https://localhost"),
                    AllowAutoRedirect = false,
                }
            )
            .AsAdmin();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFlags_NoAzureOpenAiEndpoint_ReturnsNonAiResponseAsync()
    {
        await EnsureProjectWithAFlagAsync();

        HttpResponseMessage response = await _client.GetAsync(
            $"/api/v1/projects/{ProjectKey}/flags"
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyList<FlagDefinitionResponse>? body = await response.Content.ReadFromJsonAsync<
            IReadOnlyList<FlagDefinitionResponse>
        >();
        body.ShouldNotBeNull().ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealthAnalysis_NoAzureOpenAiEndpoint_Returns503ProblemDetailsAsync()
    {
        // A Project with no Flags returns 200 without calling the AI, so give it one.
        await EnsureProjectWithAFlagAsync();

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/api/v1/projects/{ProjectKey}/health-analysis",
            new { }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType.ShouldNotBeNull();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");

        ProblemDetails? body = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        body.ShouldNotBeNull();
        body!.Status.ShouldBe((int)HttpStatusCode.ServiceUnavailable);
        body.Type.ShouldBe("https://tools.ietf.org/html/rfc9110#section-15.6.4");
        body.Title.ShouldBe("Flag health analysis is currently unavailable.");
    }

    /// <summary>Creates the Project and one Flag, once per fixture: a second call gets 409s and changes nothing.</summary>
    private async Task EnsureProjectWithAFlagAsync()
    {
        HttpResponseMessage project = await _client.PostAsJsonAsync(
            "/api/v1/projects",
            new { key = ProjectKey, name = "Resilience" }
        );
        project.StatusCode.ShouldBeOneOf(HttpStatusCode.Created, HttpStatusCode.Conflict);

        HttpResponseMessage flag = await _client.PostAsJsonAsync(
            $"/api/v1/projects/{ProjectKey}/flags",
            new
            {
                key = "dark-mode",
                name = "Dark mode",
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );
        flag.StatusCode.ShouldBeOneOf(HttpStatusCode.Created, HttpStatusCode.Conflict);
    }

    public sealed class MissingAzureOpenAiEndpointFactory
        : WebApplicationFactory<Program>,
            IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(
            "postgres:16"
        ).Build();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Staging");
            builder.UseTestAuthentication();

            builder.ConfigureAppConfiguration(config =>
            {
                config.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Azure:KeyVaultUri"] = "",
                        ["AzureOpenAI:Endpoint"] = "",
                    }
                );
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<BanderasDbContext>>();
                services.RemoveAll<BanderasDbContext>();

                services.AddDbContext<BanderasDbContext>(options =>
                    options.UseNpgsql(_postgres.GetConnectionString())
                );
            });
        }

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();

            _ = CreateClient(
                new WebApplicationFactoryClientOptions
                {
                    BaseAddress = new Uri("https://localhost"),
                    AllowAutoRedirect = false,
                }
            );

            using IServiceScope scope = Services.CreateScope();
            BanderasDbContext dbContext =
                scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
            await dbContext.Database.MigrateAsync();
        }

        public new async Task DisposeAsync()
        {
            await _postgres.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
