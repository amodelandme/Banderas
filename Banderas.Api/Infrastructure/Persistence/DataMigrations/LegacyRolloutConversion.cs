using System.Text.Json;
using Banderas.Api.Infrastructure.Persistence.Migrations;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.ValueObjects;
using Banderas.Evaluation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Banderas.Api.Infrastructure.Persistence.DataMigrations;

/// <summary>
/// Converts every stored rollout of the old types, <c>everyone</c>, <c>percentage</c> and <c>roles</c>, to the
/// equivalent <c>rules</c> document (#160), so the engine and the SDK know one format. Runs wherever migrations
/// run (see <see cref="MigrationDataSteps"/>), inside the migration lock.
/// </summary>
/// <remarks>
/// <para>
/// Every user keeps their Variation and Reason: <c>everyone {v}</c> becomes no Rules and a Fallthrough serving
/// <c>v</c>; <c>percentage {p, v, o}</c> a Fallthrough Split <c>[{v, p}, {o, 100 − p}]</c>, which puts every
/// Bucket where the percentage did (spec #154); <c>roles {R, v, o}</c> one Rule <c>roles in R</c> serving
/// <c>v</c> and a Fallthrough serving <c>o</c>, so a match now also reports <c>ruleIndex</c> 0. A percentage
/// whose two Variations are the same can't be a Split, which names each Variation once: it becomes a
/// Fallthrough serving that Variation, so everyone still gets it, with Reason Default rather than Split.
/// </para>
/// <para>
/// Each converted config gets one <c>flag.config.migrated</c> Audit Entry by the system Actor, with the whole
/// rollout before and after, saved in the same transaction as the change. It changes nothing else: on/off and
/// the Off Variation stay, and Archived Flags are converted too. A config already of type <c>rules</c> isn't
/// touched, so running it again changes nothing and audits nothing.
/// </para>
/// <para>
/// When an old document doesn't convert to a rollout the engine accepts with the Flag's menu, it throws and
/// converts nothing, naming the config: a half-converted database would serve two formats.
/// </para>
/// </remarks>
internal static class LegacyRolloutConversion
{
    /// <summary>
    /// Each old rollout format's <c>type</c> and its fields, every one required, as the old engine read them.
    /// Keep in step with the three filters below.
    /// </summary>
    private static readonly Dictionary<string, string[]> LegacyFields = new(StringComparer.Ordinal)
    {
        ["everyone"] = ["type", "variation"],
        ["percentage"] = ["type", "percentage", "variation", "otherwise"],
        ["roles"] = ["type", "roles", "variation", "otherwise"],
    };

    /// <summary>The migration that creates the audit log, the last table this step writes to.</summary>
    internal static readonly string RequiredMigrationId =
        MigrationDataSteps.MigrationId<AddAuditEntries>();

    // One jsonb @> filter per old type, so the query finds them by the GIN-friendly containment operator.
    private const string EveryoneFilter = """{"type":"everyone"}""";
    private const string PercentageFilter = """{"type":"percentage"}""";
    private const string RolesFilter = """{"type":"roles"}""";

    /// <summary>A stored config of an old type, with what its conversion and Audit Entry need.</summary>
    private sealed record LegacyConfig(
        EnvironmentConfig Config,
        Guid ProjectId,
        string ProjectKey,
        string FlagKey,
        string EnvironmentKey,
        IReadOnlyList<Variation> Variations
    );

    /// <summary>
    /// Converts and audits every stored rollout of an old type, in one transaction (EF Core's, during a migration)
    /// that holds the Project lock
    /// (<c>FOR NO KEY UPDATE</c>, as <see cref="ProjectRepository.InProjectLockAsync{T}"/> takes it) on every
    /// Project that has one, so an instance still serving requests can't change a menu or config in between.
    /// </summary>
    /// <param name="db">The context the migration ran on.</param>
    /// <param name="applied">The IDs of the applied migrations.</param>
    /// <param name="ct">Cancels the step.</param>
    /// <exception cref="InvalidOperationException">An old rollout doesn't convert to a valid <c>rules</c> rollout.</exception>
    public static async Task ConvertAsync(
        BanderasDbContext db,
        IReadOnlyCollection<string> applied,
        CancellationToken ct
    )
    {
        // Also runs after a downgrade, possibly to before the tables existed.
        if (!applied.Contains(RequiredMigrationId))
        {
            return;
        }

        // EF Core runs the seeding delegates in its own transaction, which the lock below then holds until EF
        // commits. A caller without one gets a transaction of this step's own, rolled back on dispose unless
        // committed.
        await using IDbContextTransaction? own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        Guid[] projectIds =
        [
            .. (await FindAsync(db, tracked: false, ct)).Select(row => row.ProjectId).Distinct(),
        ];
        if (projectIds.Length == 0)
        {
            return;
        }

        // In Id order, so two writers locking several Projects can't deadlock. Then read again under the lock.
        await db.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Id" = ANY({projectIds}) ORDER BY "Id" FOR NO KEY UPDATE""",
            ct
        );

        foreach (LegacyConfig row in await FindAsync(db, tracked: true, ct))
        {
            string before = row.Config.Rollout;
            string? after = ToRules(before);
            RolloutParseResult? parsed = after is null
                ? null
                : Rollout.Parse(after, row.Variations.Select(v => v.Key));
            if (parsed?.Rollout is null)
            {
                string why = parsed is null
                    ? "it isn't a valid rollout of its type."
                    : string.Join(" ", parsed.Errors);
                throw new InvalidOperationException(
                    $"Flag '{row.FlagKey}' in Environment '{row.EnvironmentKey}' of Project "
                        + $"'{row.ProjectKey}' has a stored rollout that can't be converted to 'rules': "
                        + $"{why} Nothing was converted. The rollout: {before}"
                );
            }

            // Stored as the configure operation stores a rollout: the engine's canonical form. Not through
            // FlagDefinition.Configure / EnvironmentConfigRules.TryConfigure on purpose: Archived Flags' configs
            // convert too, the config's other fields don't change, and a writer's limit (which an old document
            // may exceed) must never stop a migration. The engine's parse above is the check that matters.
            string converted = parsed.Rollout.ToJson();
            db.Entry(row.Config).Property(c => c.Rollout).CurrentValue = converted;
            await db.AuditEntries.AddAsync(
                AuditTrail.ConfigMigrated(
                    Caller.System,
                    row.ProjectKey,
                    row.EnvironmentKey,
                    row.FlagKey,
                    before,
                    converted
                ),
                ct
            );
        }

        await db.SaveChangesAsync(ct);
        if (own is not null)
        {
            await own.CommitAsync(ct);
        }
    }

    /// <summary>Every stored config whose rollout is of an old type, Archived Flags' included, in key order.</summary>
    private static Task<List<LegacyConfig>> FindAsync(
        BanderasDbContext db,
        bool tracked,
        CancellationToken ct
    )
    {
        IQueryable<EnvironmentConfig> configs = tracked
            ? db.EnvironmentConfigs
            : db.EnvironmentConfigs.AsNoTracking();
        return (
            from config in configs
            where
                EF.Functions.JsonContains(config.Rollout, EveryoneFilter)
                || EF.Functions.JsonContains(config.Rollout, PercentageFilter)
                || EF.Functions.JsonContains(config.Rollout, RolesFilter)
            join flag in db.FlagDefinitions on config.FlagDefinitionId equals flag.Id
            join environment in db.Environments on config.EnvironmentId equals environment.Id
            join project in db.Projects on flag.ProjectId equals project.Id
            orderby project.Key, flag.Key, environment.Key
            select new LegacyConfig(
                config,
                project.Id,
                project.Key,
                flag.Key,
                environment.Key,
                flag.Variations
            )
        ).ToListAsync(ct);
    }

    /// <summary>
    /// The <c>rules</c> document equivalent to an old one, or <see langword="null"/> when the old engine would
    /// have rejected it (ParseError): a field missing, of the wrong type or not of its type (ADR-0013), or a
    /// blank role. Converting such a rollout would make a Flag that fails closed serve a Variation. The rest of
    /// the old validation (Variations named and in the menu, the percentage's range and decimals) the caller's
    /// parse of the result applies.
    /// </summary>
    private static string? ToRules(string legacy)
    {
        using JsonDocument document = JsonDocument.Parse(legacy);
        JsonElement root = document.RootElement;
        if (
            root.ValueKind != JsonValueKind.Object
            || !LegacyFields.TryGetValue(StringOrEmpty(root, "type"), out string[]? fields)
            || !root.EnumerateObject()
                .Select(field => field.Name)
                .Order(StringComparer.Ordinal)
                .SequenceEqual(fields.Order(StringComparer.Ordinal))
            || Roles(root).Any(string.IsNullOrWhiteSpace)
        )
        {
            return null;
        }

        string variation = StringOrEmpty(root, "variation");
        string otherwise = StringOrEmpty(root, "otherwise");
        RulesRollout rules = StringOrEmpty(root, "type") switch
        {
            "everyone" => new([], new Serve(Variation: variation)),
            "percentage" when variation == otherwise => new([], new Serve(Variation: variation)),
            "percentage" => new(
                [],
                new Serve(
                    Split:
                    [
                        new SplitEntry(variation, Percentage(root)),
                        new SplitEntry(otherwise, Serve.TotalWeight - Percentage(root)),
                    ]
                )
            ),
            "roles" => new(
                [
                    new Rule(
                        [
                            new Condition(
                                Condition.RolesAttribute,
                                Condition.InOperator,
                                [.. Roles(root).Select(AttributeValue.FromString)]
                            ),
                        ],
                        new Serve(Variation: variation)
                    ),
                ],
                new Serve(Variation: otherwise)
            ),
            string type => throw new InvalidOperationException(
                $"'{type}' isn't an old rollout type."
            ),
        };
        return rules.ToJson();
    }

    private static string StringOrEmpty(JsonElement root, string field) =>
        root.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : string.Empty;

    /// <summary>The percentage, or -1 (which the Split's validation rejects) when it isn't a number.</summary>
    private static decimal Percentage(JsonElement root) =>
        root.TryGetProperty("percentage", out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetDecimal(out decimal percentage)
            ? percentage
            : -1m;

    private static IEnumerable<string> Roles(JsonElement root) =>
        root.TryGetProperty("roles", out JsonElement roles)
        && roles.ValueKind == JsonValueKind.Array
            ? roles
                .EnumerateArray()
                .Select(role =>
                    role.ValueKind == JsonValueKind.String ? role.GetString()! : string.Empty
                )
            : [];
}
