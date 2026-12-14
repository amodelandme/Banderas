using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Api.Features.Audit;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Evaluation;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

/// <summary>
/// The conversion of the old rollout types to <c>rules</c> (#160, seam 4), run where migrations run: every stored
/// <c>everyone</c>, <c>percentage</c> and <c>roles</c> rollout becomes the equivalent <c>rules</c> document, every
/// user gets the same Variation and Reason as before, and each converted config leaves one
/// <c>flag.config.migrated</c> Audit Entry by the system Actor.
/// </summary>
/// <remarks>
/// The old documents are written with SQL, as an older version stored them: the API no longer accepts them.
/// What they served is <see cref="OldEngine"/>, the removed engine code kept here as the reference.
/// </remarks>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class RolloutConversionTests : IntegrationTestBase
{
    public RolloutConversionTests(BanderasApiFactory factory)
        : base(factory) { }

    private const string Roles = """["Admin","beta","Émile"]""";

    private const string EveryoneOn = """{"type":"everyone","variation":"on"}""";
    private const string PercentageZero =
        """{"type":"percentage","percentage":0,"variation":"on","otherwise":"off"}""";

    // Keys in another order than written, as Postgres jsonb may hold them.
    private const string PercentageHundred =
        """{"otherwise":"off","variation":"on","percentage":100,"type":"percentage"}""";
    private const string Percentage2704 =
        """{"type":"percentage","percentage":27.04,"variation":"on","otherwise":"off"}""";
    private const string RolesOn =
        $$"""{"type":"roles","roles":{{Roles}},"variation":"on","otherwise":"off"}""";

    /// <summary>The old rollouts, each on its own Flag (menu <c>off</c>/<c>on</c>) in staging.</summary>
    private static readonly (string Flag, string Rollout)[] OldRollouts =
    [
        ("conv-everyone", EveryoneOn),
        ("conv-pct-0", PercentageZero),
        ("conv-pct-100", PercentageHundred),
        ("conv-pct-27", Percentage2704),
        ("conv-roles", RolesOn),
    ];

    /// <summary>
    /// Users on both sides of every Split, with and without a user ID, and roles that match by ASCII case folding,
    /// don't match a non-ASCII letter in another case, or are missing.
    /// </summary>
    private static readonly (string? UserId, string[] Roles)[] Contexts =
    [
        .. Enumerable
            .Range(0, 24)
            .Select(i =>
                (
                    (string?)$"user-{i}",
                    (i % 6) switch
                    {
                        0 => Array.Empty<string>(),
                        1 => ["admin"],
                        2 => ["BETA"],
                        3 => ["émile"],
                        4 => ["Émile"],
                        _ => ["guest", "ADMIN"],
                    }
                )
            ),
        (null, ["Admin"]),
        (null, []),
    ];

    [Fact]
    public async Task Migrate_EveryUserGetsTheSameVariationAndReasonAsBeforeAsync()
    {
        foreach ((string flag, string rollout) in OldRollouts)
        {
            await CreateFlagAsync(flag);
            await StoreOldRolloutAsync(flag, "staging", rollout);
        }

        List<Outcome> before = [];
        foreach ((string flag, string rollout) in OldRollouts)
        {
            string salt = await SaltOfAsync(flag);
            before.AddRange(
                Contexts.Select(context =>
                    OldEngine.Evaluate(flag, salt, rollout, context.UserId, context.Roles)
                )
            );
        }

        // The test can tell a wrong conversion from a right one: both Variations occur in the 27.04% Split.
        before
            .Where(o => o.Flag == "conv-pct-27" && o.ErrorCode is null)
            .Select(o => o.Variation)
            .Distinct()
            .Count()
            .ShouldBe(2);

        await MigrateAsync();

        List<Outcome> after = [];
        foreach ((string flag, _) in OldRollouts)
        {
            foreach ((string? userId, string[] roles) in Contexts)
            {
                after.Add(await EvaluateAsync(flag, userId, roles));
            }
        }

        after.ShouldBe(before);
    }

    [Fact]
    public async Task Migrate_ConvertedRolesMatch_GainRuleIndexZeroAsync()
    {
        await CreateFlagAsync("conv-roles");
        await StoreOldRolloutAsync("conv-roles", "staging", RolesOn);

        await MigrateAsync();

        using JsonDocument match = await EvaluateRawAsync("conv-roles", "u-1", ["admin"]);
        match.RootElement.GetProperty("reason").GetString().ShouldBe("TargetingMatch");
        match.RootElement.GetProperty("ruleIndex").GetInt32().ShouldBe(0);

        using JsonDocument noMatch = await EvaluateRawAsync("conv-roles", "u-1", ["guest"]);
        noMatch.RootElement.GetProperty("reason").GetString().ShouldBe("Default");
        noMatch.RootElement.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Migrate_StoresRulesAndAuditsEachConvertedConfigOnceAsSystemAsync()
    {
        await CreateFlagAsync("conv-everyone");
        await StoreOldRolloutAsync("conv-everyone", "staging", EveryoneOn);
        await CreateFlagAsync("conv-pct-27");
        await StoreOldRolloutAsync("conv-pct-27", "staging", Percentage2704);
        await StoreOldRolloutAsync(
            "conv-pct-27",
            "development",
            """{"type":"everyone","variation":"off"}"""
        );
        await CreateFlagAsync("conv-roles");
        await StoreOldRolloutAsync("conv-roles", "production", RolesOn);
        // An Archived Flag's config is converted too: every stored rollout is rules afterwards.
        await CreateFlagAsync("conv-archived");
        (
            await Client.DeleteAsync("/api/v1/projects/default/flags/conv-archived")
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await StoreOldRolloutAsync("conv-archived", "staging", PercentageZero);
        int auditedBefore = (await ReadAuditAsync()).Count;

        await MigrateAsync();

        (await CountStoredRolloutsNotOfTypeRulesAsync()).ShouldBe(0);
        List<AuditEntryResponse> migrated =
        [
            .. (await ReadAuditAsync()).Where(e => e.Action == "flag.config.migrated"),
        ];
        migrated
            .Select(e => $"{e.Target}@{e.Environment}")
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                "conv-archived@staging",
                "conv-everyone@staging",
                "conv-pct-27@development",
                "conv-pct-27@staging",
                "conv-roles@production",
            ]);
        migrated.ShouldAllBe(e => e.Actor == new AuditActorResponse("system", "System"));
        migrated.ShouldAllBe(e => e.Project == "default");
        (await ReadAuditAsync()).Count.ShouldBe(auditedBefore + migrated.Count);

        AssertRolloutChange(
            migrated,
            "conv-everyone@staging",
            EveryoneOn,
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
        );
        AssertRolloutChange(
            migrated,
            "conv-pct-27@staging",
            Percentage2704,
            """
            {"type":"rules","rules":[],"fallthrough":{"split":[
              {"variation":"on","weight":27.04},{"variation":"off","weight":72.96}]}}
            """
        );
        AssertRolloutChange(
            migrated,
            "conv-archived@staging",
            PercentageZero,
            """
            {"type":"rules","rules":[],"fallthrough":{"split":[
              {"variation":"on","weight":0},{"variation":"off","weight":100}]}}
            """
        );
        AssertRolloutChange(
            migrated,
            "conv-roles@production",
            RolesOn,
            $$$"""
            {"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":{{{Roles}}}}],
              "serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}
            """
        );
    }

    [Fact]
    public async Task Migrate_Twice_ChangesNothingAndAuditsNothingMoreAsync()
    {
        foreach ((string flag, string rollout) in OldRollouts)
        {
            await CreateFlagAsync(flag);
            await StoreOldRolloutAsync(flag, "staging", rollout);
        }

        await MigrateAsync();
        IReadOnlyList<AuditEntryResponse> audited = await ReadAuditAsync();
        string[] stored = await ReadStoredRolloutsAsync();

        await MigrateAsync();

        (await ReadAuditAsync()).Count.ShouldBe(audited.Count);
        (await ReadStoredRolloutsAsync()).ShouldBe(stored);
    }

    [Fact]
    public async Task Migrate_PercentageServingOneVariationEitherWay_ServesItFromTheFallthroughAsync()
    {
        // A Split can't name a Variation twice, so this one becomes a plain Fallthrough: the same Variation for
        // everyone, now with Reason Default and no user ID needed.
        await CreateFlagAsync("conv-same");
        await StoreOldRolloutAsync(
            "conv-same",
            "staging",
            """{"type":"percentage","percentage":30,"variation":"on","otherwise":"on"}"""
        );

        await MigrateAsync();

        (await EvaluateAsync("conv-same", "user-1", [])).ShouldBe(
            new Outcome("conv-same", "on", "Default", null)
        );
        (await EvaluateAsync("conv-same", null, [])).ShouldBe(
            new Outcome("conv-same", "on", "Default", null)
        );
    }

    /// <summary>
    /// Old rollouts the old engine rejected (ParseError): converting one would turn a Flag that fails closed into
    /// one that serves a Variation.
    /// </summary>
    [Theory]
    [InlineData("""{"type":"everyone","variation":"gone"}""")] // not in the menu
    [InlineData("""{"type":"everyone","variation":"on","bucketBy":"country"}""")] // unknown field (ADR-0013)
    [InlineData("""{"type":"percentage","percentage":12.345,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","percentage":"50","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":["beta"," "],"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":["beta"],"variation":"on"}""")] // missing field
    public async Task Migrate_AnOldRolloutTheOldEngineRejected_ConvertsNothingAndFailsAsync(
        string rollout
    )
    {
        await CreateFlagAsync("conv-everyone");
        await StoreOldRolloutAsync("conv-everyone", "staging", EveryoneOn);
        await CreateFlagAsync("conv-broken");
        await StoreOldRolloutAsync("conv-broken", "staging", rollout);
        int audited = (await ReadAuditAsync()).Count;

        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            MigrateAsync
        );

        thrown.Message.ShouldContain("conv-broken", Case.Sensitive);
        thrown.Message.ShouldContain("staging", Case.Sensitive);
        (await CountStoredRolloutsNotOfTypeRulesAsync()).ShouldBe(2);
        (await ReadAuditAsync()).Count.ShouldBe(audited);
    }

    [Fact]
    public async Task Migrate_WaitsForTheProjectLockOfAProjectItConvertsAsync()
    {
        // An instance still serving requests holds the lock while it checks a config against the menu.
        await CreateFlagAsync("conv-everyone");
        await StoreOldRolloutAsync("conv-everyone", "staging", EveryoneOn);
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other =
            await scope.DbContext.Database.BeginTransactionAsync();
        await scope.DbContext.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Key" = 'default' FOR NO KEY UPDATE"""
        );

        Task migrate = MigrateAsync();
        await Should.ThrowAsync<TimeoutException>(
            () => migrate.WaitAsync(TimeSpan.FromMilliseconds(500)),
            "The conversion should wait for the Project lock."
        );
        await other.CommitAsync();

        await migrate;
        (await CountStoredRolloutsNotOfTypeRulesAsync()).ShouldBe(0);
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Outcome(string Flag, string? Variation, string Reason, string? ErrorCode);

    private static void AssertRolloutChange(
        IEnumerable<AuditEntryResponse> entries,
        string targetAtEnvironment,
        string before,
        string after
    )
    {
        AuditEntryResponse entry = entries.Single(e =>
            $"{e.Target}@{e.Environment}" == targetAtEnvironment
        );
        using JsonDocument expected = JsonDocument.Parse(
            $$$"""{"rollout":{"before":{{{before}}},"after":{{{after}}}}}"""
        );
        JsonElement
            .DeepEquals(entry.Changes, expected.RootElement)
            .ShouldBeTrue($"{targetAtEnvironment}: {entry.Changes.GetRawText()}");
    }

    private async Task CreateFlagAsync(string key) =>
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects/default/flags",
                new
                {
                    key,
                    name = key,
                    variations = new[]
                    {
                        new
                        {
                            key = "off",
                            kind = "Boolean",
                            value = "false",
                        },
                        new
                        {
                            key = "on",
                            kind = "Boolean",
                            value = "true",
                        },
                    },
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

    /// <summary>Turns the Flag on in the Environment with a rollout as an older version stored it.</summary>
    private async Task StoreOldRolloutAsync(string flag, string environment, string rollout)
    {
        using RepositoryScope scope = new(Factory.Services);
        int updated = await scope.DbContext.Database.ExecuteSqlAsync(
            $"""
            UPDATE environment_configs c SET "IsOn" = true, "Rollout" = CAST({rollout} AS jsonb)
            FROM flag_definitions f, environments e
            WHERE c."FlagDefinitionId" = f."Id" AND c."EnvironmentId" = e."Id"
              AND f."Key" = {flag} AND e."Key" = {environment}
            """
        );
        updated.ShouldBe(1);
    }

    private async Task<string> SaltOfAsync(string flag)
    {
        using RepositoryScope scope = new(Factory.Services);
        return await scope
            .DbContext.FlagDefinitions.Where(f => f.Key == flag)
            .Select(f => f.Salt)
            .SingleAsync();
    }

    private async Task MigrateAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        await scope.DbContext.Database.MigrateAsync();
    }

    private async Task<int> CountStoredRolloutsNotOfTypeRulesAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        return await scope
            .DbContext.Database.SqlQuery<int>(
                $"""SELECT count(*)::int AS "Value" FROM environment_configs WHERE "Rollout"->>'type' <> 'rules'"""
            )
            .SingleAsync();
    }

    private async Task<string[]> ReadStoredRolloutsAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        return
        [
            .. await scope
                .DbContext.EnvironmentConfigs.OrderBy(c => c.Id)
                .Select(c => c.Rollout)
                .ToListAsync(),
        ];
    }

    private async Task<IReadOnlyList<AuditEntryResponse>> ReadAuditAsync() =>
        (
            await Client.GetFromJsonAsync<AuditPageResponse>("/api/v1/audit?limit=200", JsonOptions)
        )!.Entries;

    private HttpClient? _sdkClient;

    private async Task<JsonDocument> EvaluateRawAsync(string flag, string? userId, string[] roles)
    {
        _sdkClient ??= await CreateSdkKeyClientAsync("staging");
        string body = JsonSerializer.Serialize(new { userId, roles });
        HttpResponseMessage response = await _sdkClient.PostAsync(
            $"/api/v1/projects/default/environments/staging/flags/{flag}/evaluate",
            new StringContent(body, Encoding.UTF8, "application/json")
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadRawJsonAsync(response);
    }

    private async Task<Outcome> EvaluateAsync(string flag, string? userId, string[] roles)
    {
        using JsonDocument body = await EvaluateRawAsync(flag, userId, roles);
        JsonElement root = body.RootElement;
        return new Outcome(
            flag,
            root.GetProperty("variationKey").GetString(),
            root.GetProperty("reason").GetString()!,
            root.GetProperty("errorCode").GetString()
        );
    }

    /// <summary>
    /// How the engine evaluated the old rollout types before #160 removed them, for a Flag that is on with a valid
    /// rollout and a salt: the reference the converted rollouts must reproduce.
    /// </summary>
    private static class OldEngine
    {
        public static Outcome Evaluate(
            string flag,
            string salt,
            string rollout,
            string? userId,
            string[] roles
        )
        {
            using JsonDocument document = JsonDocument.Parse(rollout);
            JsonElement root = document.RootElement;
            string variation = root.GetProperty("variation").GetString()!;
            switch (root.GetProperty("type").GetString())
            {
                case "everyone":
                    return new(flag, variation, "Default", null);

                case "percentage":
                    if (string.IsNullOrEmpty(userId))
                    {
                        return new(flag, null, "Error", "TargetingKeyMissing");
                    }

                    bool included = Bucketing.IsIncluded(
                        Bucketing.GetBucket(flag, salt, userId),
                        root.GetProperty("percentage").GetDecimal()
                    );
                    return new(
                        flag,
                        included ? variation : root.GetProperty("otherwise").GetString(),
                        "Split",
                        null
                    );

                case "roles":
                    string[] listed =
                    [
                        .. root.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!),
                    ];
                    return roles.Any(role => listed.Any(l => AsciiCaseEqual(l, role)))
                        ? new(flag, variation, "TargetingMatch", null)
                        : new(flag, root.GetProperty("otherwise").GetString(), "Default", null);

                default:
                    throw new ArgumentException($"Not an old rollout: {rollout}", nameof(rollout));
            }
        }

        /// <summary>Ordinal, except that ASCII letters fold: the old <c>roles</c> type's rule.</summary>
        private static bool AsciiCaseEqual(string left, string right) =>
            left.Length == right.Length
            && left.Zip(right)
                .All(pair => pair.First == pair.Second || Fold(pair.First) == Fold(pair.Second));

        private static char Fold(char c) => c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
    }
}
