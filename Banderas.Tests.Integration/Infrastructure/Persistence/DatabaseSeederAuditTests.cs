using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Api.Features.Audit;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

/// <summary>
/// The Development demo seeder writes the audit log as the system caller (#125, seam 4): a
/// <c>flag.created</c> for each Flag it inserts and a <c>flag.config.updated</c> for each config it sets, and
/// nothing for Flags it skips.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class DatabaseSeederAuditTests : IntegrationTestBase
{
    public DatabaseSeederAuditTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task SeedAsync_AuditsEachInsertedFlagAndConfigAsSystemAsync()
    {
        await SeedAsync(); // the base class cleared the demo Flags

        IReadOnlyList<AuditEntryResponse> entries = await ReadAuditAsync();

        entries.ShouldAllBe(e => e.Actor == new AuditActorResponse("system", "System"));
        entries.ShouldAllBe(e => e.Project == "default");
        entries
            .Where(e => e.Action == "flag.created")
            .Select(e => e.Target)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["beta-features", "dark-mode", "maintenance-mode", "new-dashboard"]);
        entries
            .Where(e => e.Action == "flag.config.updated")
            .Select(e => $"{e.Target}@{e.Environment}")
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                "beta-features@development",
                "dark-mode@development",
                "dark-mode@staging",
                "maintenance-mode@development",
                "new-dashboard@development",
                "new-dashboard@staging",
            ]);
        entries.Count.ShouldBe(10);

        // Before: the default config each Flag got; after: the seeded one.
        AuditEntryResponse maintenance = entries.Single(e =>
            e.Action == "flag.config.updated" && e.Target == "maintenance-mode"
        );
        using JsonDocument expected = JsonDocument.Parse(
            """
            {"rollout": {
              "before": {"type": "rules", "rules": [], "fallthrough": {"variation": "off"}},
              "after": {"type": "rules", "rules": [], "fallthrough": {"variation": "on"}}
            }}
            """
        );
        JsonElement
            .DeepEquals(maintenance.Changes, expected.RootElement)
            .ShouldBeTrue(maintenance.Changes.GetRawText());
    }

    [Fact]
    public async Task SeedAsync_AuditsNothingWhenItInsertsNothingAsync()
    {
        await SeedAsync();
        int seeded = (await ReadAuditAsync()).Count;

        await SeedAsync(); // every Key is taken now

        (await ReadAuditAsync()).Count.ShouldBe(seeded);
    }

    private async Task SeedAsync()
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(reset: false);
    }

    private async Task<IReadOnlyList<AuditEntryResponse>> ReadAuditAsync() =>
        (
            await Client.GetFromJsonAsync<AuditPageResponse>("/api/v1/audit?limit=200", JsonOptions)
        )!.Entries;
}
