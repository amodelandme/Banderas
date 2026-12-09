using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// Flag create and Environment create in the same Project take turns on the Project lock, so a Flag
/// committed while an Environment is being created still gets a config there, and the other way round (#88).
/// </summary>
/// <remarks>
/// Each test plays the other request itself: it takes the Project lock in its own transaction, writes,
/// starts the HTTP request (which must wait), then commits.
/// </remarks>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagConfigRaceTests : IntegrationTestBase
{
    private static readonly TimeSpan BlockedFor = TimeSpan.FromMilliseconds(500);

    public FlagConfigRaceTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task CreateEnvironment_WaitsForAConcurrentFlagCreate_AndGivesThatFlagAConfigAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other = await BeginLockedAsync(scope);
        Project project = await DefaultProjectAsync(scope);
        List<Environment> environments = await scope
            .DbContext.Environments.Where(e => e.ProjectId == project.Id)
            .ToListAsync();
        scope.DbContext.FlagDefinitions.Add(
            new FlagDefinition(project, "racer", "Racer", OffOnly, environments)
        );
        await scope.DbContext.SaveChangesAsync();

        Task<HttpResponseMessage> createEnvironment = Client.PostAsJsonAsync(
            "/api/v1/projects/default/environments",
            new
            {
                key = "qa",
                name = "QA",
                isProduction = false,
            },
            JsonOptions
        );
        await AssertWaitsAsync(createEnvironment);
        await other.CommitAsync();

        (await createEnvironment).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ConfiguredEnvironmentsAsync("racer")).ShouldContain("qa");
    }

    [Fact]
    public async Task CreateFlag_WaitsForAConcurrentEnvironmentCreate_AndGetsAConfigThereAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other = await BeginLockedAsync(scope);
        Project project = await DefaultProjectAsync(scope);
        scope.DbContext.Environments.Add(new Environment(project, "qa", "QA", false));
        await scope.DbContext.SaveChangesAsync();

        Task<HttpResponseMessage> createFlag = Client.PostAsJsonAsync(
            "/api/v1/projects/default/flags",
            new
            {
                key = "racer",
                name = "Racer",
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            },
            JsonOptions
        );
        await AssertWaitsAsync(createFlag);
        await other.CommitAsync();

        (await createFlag).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ConfiguredEnvironmentsAsync("racer")).ShouldContain("qa");
    }

    private static readonly IReadOnlyList<Variation> OffOnly =
    [
        new("off", VariationKind.Boolean, "false"),
    ];

    private static async Task<IDbContextTransaction> BeginLockedAsync(RepositoryScope scope)
    {
        IDbContextTransaction transaction = await scope.DbContext.Database.BeginTransactionAsync();
        await scope.DbContext.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Key" = 'default' FOR NO KEY UPDATE"""
        );
        return transaction;
    }

    private static Task<Project> DefaultProjectAsync(RepositoryScope scope) =>
        scope.DbContext.Projects.SingleAsync(p => p.Key == "default");

    /// <summary>The request is still running after <see cref="BlockedFor"/>: it waits for the lock.</summary>
    private static async Task AssertWaitsAsync(Task<HttpResponseMessage> request) =>
        await Should.ThrowAsync<TimeoutException>(
            () => request.WaitAsync(BlockedFor),
            "The request should wait for the Project lock."
        );

    private async Task<string?[]> ConfiguredEnvironmentsAsync(string flagKey)
    {
        using JsonDocument flag = await ReadRawJsonAsync(
            await Client.GetAsync($"/api/v1/projects/default/flags/{flagKey}")
        );
        return
        [
            .. flag
                .RootElement.GetProperty("environments")
                .EnumerateArray()
                .Select(c => c.GetProperty("environment").GetString()),
        ];
    }
}
