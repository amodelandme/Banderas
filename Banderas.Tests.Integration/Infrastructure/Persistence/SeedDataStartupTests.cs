using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Banderas.Evaluation;
using Banderas.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

[Trait("Category", "Integration")]
public sealed class SeedDataStartupTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplicationStartup_FreshDatabase_HasNoOldFlagsTableAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using var scope = new Fixtures.RepositoryScope(factory.Services);

            List<string> tables = await scope
                .DbContext.Database.SqlQueryRaw<string>(
                    "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'"
                )
                .ToListAsync();

            tables.ShouldNotContain("flags");
            tables.ShouldContain("flag_definitions");
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    private const string DefaultFlagsRoute = "/api/v1/projects/default/flags";

    /// <summary>One Environment's config as the API returns it.</summary>
    private sealed record ExpectedConfig(bool IsOn, string OffVariation, string Rollout);

    private static readonly Dictionary<string, Dictionary<string, ExpectedConfig>> ExpectedConfigs =
        new()
        {
            ["beta-features"] = new()
            {
                ["development"] = new(
                    true,
                    "off",
                    """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["Admin","Beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
                ),
                ["staging"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
                ),
                ["production"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
                ),
            },
            ["dark-mode"] = new()
            {
                ["development"] = new(
                    true,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
                ),
                ["staging"] = new(
                    true,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
                ),
                ["production"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
                ),
            },
            ["maintenance-mode"] = new()
            {
                ["development"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
                ),
                ["staging"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
                ),
                ["production"] = new(
                    false,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
                ),
            },
            ["new-dashboard"] = new()
            {
                ["development"] = new(
                    true,
                    "low",
                    """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"high","weight":30},{"variation":"low","weight":70}]}}"""
                ),
                ["staging"] = new(
                    true,
                    "low",
                    """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"high","weight":50},{"variation":"low","weight":50}]}}"""
                ),
                ["production"] = new(
                    false,
                    "low",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"low"}}"""
                ),
            },
        };

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplicationStartup_SeedsDemoFlagDefinitionsInTheDefaultProjectAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            using JsonDocument flags = JsonDocument.Parse(
                await client.GetStringAsync(DefaultFlagsRoute)
            );

            flags
                .RootElement.EnumerateArray()
                .Select(f => f.GetProperty("key").GetString())
                .ShouldBe(ExpectedConfigs.Keys, ignoreOrder: true);

            foreach (JsonElement flag in flags.RootElement.EnumerateArray())
            {
                string key = flag.GetProperty("key").GetString()!;
                Dictionary<string, ExpectedConfig> expected = ExpectedConfigs[key];

                List<JsonElement> configs = [.. flag.GetProperty("environments").EnumerateArray()];
                configs
                    .Select(c => c.GetProperty("environment").GetString())
                    .ShouldBe(["development", "staging", "production"], key);

                foreach (JsonElement config in configs)
                {
                    string environment = config.GetProperty("environment").GetString()!;
                    (bool isOn, string offVariation, string rollout) = expected[environment];
                    string where = $"{key} in {environment}";

                    config.GetProperty("isOn").GetBoolean().ShouldBe(isOn, where);
                    config.GetProperty("offVariation").GetString().ShouldBe(offVariation, where);
                    JsonNode
                        .DeepEquals(
                            JsonNode.Parse(config.GetProperty("rollout").GetRawText()),
                            JsonNode.Parse(rollout)
                        )
                        .ShouldBeTrue($"{where}: {config.GetProperty("rollout").GetRawText()}");
                }
            }
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplicationStartup_SeedsNewDashboardWithItsThreeNumberVariationsAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            using JsonDocument flag = JsonDocument.Parse(
                await client.GetStringAsync($"{DefaultFlagsRoute}/new-dashboard")
            );

            flag.RootElement.GetProperty("name").GetString().ShouldBe("New dashboard");
            flag.RootElement.GetProperty("variations")
                .EnumerateArray()
                .Select(v =>
                    (
                        v.GetProperty("key").GetString(),
                        v.GetProperty("kind").GetString(),
                        v.GetProperty("value").GetString()
                    )
                )
                .ShouldBe([
                    ("low", "Number", "0"),
                    ("mid", "Number", "50"),
                    ("high", "Number", "100"),
                ]);
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SeedingAgain_AddsAndChangesNothingAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            string before = await client.GetStringAsync(DefaultFlagsRoute);

            using (IServiceScope scope = factory.Services.CreateScope())
            {
                await scope
                    .ServiceProvider.GetRequiredService<DatabaseSeeder>()
                    .SeedAsync(reset: false);
            }

            string after = await client.GetStringAsync(DefaultFlagsRoute);
            after.ShouldBe(before);
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task EverySeededConfig_PassesTheEnginesValidationAgainstItsMenuAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            using JsonDocument flags = JsonDocument.Parse(
                await client.GetStringAsync(DefaultFlagsRoute)
            );

            foreach (JsonElement flag in flags.RootElement.EnumerateArray())
            {
                string key = flag.GetProperty("key").GetString()!;
                List<string> menu =
                [
                    .. flag.GetProperty("variations")
                        .EnumerateArray()
                        .Select(v => v.GetProperty("key").GetString()!),
                ];

                foreach (JsonElement config in flag.GetProperty("environments").EnumerateArray())
                {
                    string where = $"{key} in {config.GetProperty("environment").GetString()}";
                    menu.ShouldContain(config.GetProperty("offVariation").GetString()!, where);

                    RolloutParseResult rollout = Rollout.Parse(
                        config.GetProperty("rollout").GetRawText(),
                        menu
                    );
                    rollout.Errors.ShouldBeEmpty(where);
                }
            }
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SeedReset_RestoresSeededFlagDefinitionsAndKeepsManualOnesAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            (
                await client.PutAsJsonAsync(
                    $"{DefaultFlagsRoute}/dark-mode/environments/development",
                    new
                    {
                        isOn = false,
                        offVariation = "off",
                        rollout = new
                        {
                            type = "rules",
                            rules = Array.Empty<object>(),
                            fallthrough = new { variation = "off" },
                        },
                    }
                )
            ).EnsureSuccessStatusCode();
            (
                await client.PostAsJsonAsync(
                    DefaultFlagsRoute,
                    new
                    {
                        key = "manual-only",
                        name = "Manual only",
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
                )
            ).EnsureSuccessStatusCode();

            using (IServiceScope scope = factory.Services.CreateScope())
            {
                await scope
                    .ServiceProvider.GetRequiredService<DatabaseSeeder>()
                    .SeedAsync(reset: true);
            }

            using JsonDocument flags = JsonDocument.Parse(
                await client.GetStringAsync(DefaultFlagsRoute)
            );
            flags
                .RootElement.EnumerateArray()
                .Select(f => f.GetProperty("key").GetString())
                .ShouldBe([.. ExpectedConfigs.Keys, "manual-only"], ignoreOrder: true);

            JsonElement darkModeInDevelopment = flags
                .RootElement.EnumerateArray()
                .Single(f => f.GetProperty("key").GetString() == "dark-mode")
                .GetProperty("environments")
                .EnumerateArray()
                .Single(c => c.GetProperty("environment").GetString() == "development");
            darkModeInDevelopment.GetProperty("isOn").GetBoolean().ShouldBeTrue();
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SeedReset_LeavesAnArchivedSeededKeyTakenAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using HttpClient client = factory.CreateClient().AsAdmin();
            (await client.DeleteAsync($"{DefaultFlagsRoute}/dark-mode")).EnsureSuccessStatusCode();

            using (IServiceScope scope = factory.Services.CreateScope())
            {
                await scope
                    .ServiceProvider.GetRequiredService<DatabaseSeeder>()
                    .SeedAsync(reset: true);
            }

            (await client.GetAsync($"{DefaultFlagsRoute}/dark-mode")).StatusCode.ShouldBe(
                System.Net.HttpStatusCode.NotFound
            );
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }
}
