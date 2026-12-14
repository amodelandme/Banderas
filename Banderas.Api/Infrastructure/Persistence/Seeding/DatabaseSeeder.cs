using System.Text.Json;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using AttributeValue = Banderas.Evaluation.AttributeValue;
using Condition = Banderas.Evaluation.Condition;
using Environment = Banderas.Domain.Entities.Environment;
using Rollout = Banderas.Evaluation.Rollout;
using Rule = Banderas.Evaluation.Rule;
using RulesRollout = Banderas.Evaluation.RulesRollout;
using Serve = Banderas.Evaluation.Serve;
using SplitEntry = Banderas.Evaluation.SplitEntry;

namespace Banderas.Api.Infrastructure.Persistence.Seeding;

/// <summary>
/// Development-only demo data: flag definitions with per-Environment configs in the default Project.
/// </summary>
public sealed class DatabaseSeeder(
    BanderasDbContext db,
    ProjectRepository projects,
    ILogger<DatabaseSeeder> logger
)
{
    /// <summary>The <c>off</c>/<c>on</c> Boolean menu most demo Flags use.</summary>
    private static IReadOnlyList<Variation> DefaultBooleanMenu() =>
        [new("off", VariationKind.Boolean, "false"), new("on", VariationKind.Boolean, "true")];

    /// <summary>
    /// Three-variation demo menu used by exactly one seed flag
    /// (<c>new-dashboard</c>) so smoke-test and the dev-loop
    /// can demonstrate multivariate menus from <c>docker compose up</c> onward.
    /// </summary>
    /// <remarks>
    /// Uses <see cref="VariationKind.Number"/> rather than Boolean: the spec
    /// originally suggested a 3-Boolean menu (<c>off/on/beta</c>) but that would
    /// require duplicate values (<c>true</c> for both <c>on</c> and <c>beta</c>),
    /// which violates the unique-values invariant 5. Number is the next-simplest
    /// kind that exercises a non-default menu shape.
    /// </remarks>
    private static IReadOnlyList<Variation> ThreeVariationDemoMenu() =>
        [
            new("low", VariationKind.Number, "0"),
            new("mid", VariationKind.Number, "50"),
            new("high", VariationKind.Number, "100"),
        ];

    /// <summary>
    /// The demo Flags: one definition per Flag, with a config in the Environments listed. Every other
    /// Environment keeps the default config (off, serving the first Variation).
    /// </summary>
    private static readonly SeedFlagDefinition[] FlagDefinitionManifest =
    [
        new(
            "dark-mode",
            "Dark mode",
            "Toggles the dark theme across the web app.",
            ["squad-ui", "theme"],
            DefaultBooleanMenu(),
            [
                new("development", true, "off", ServeToEveryone("on")),
                new("staging", true, "off", ServeToEveryone("on")),
            ]
        ),
        new(
            "new-dashboard",
            "New dashboard",
            "Gradual rollout of the redesigned analytics dashboard.",
            ["squad-analytics", "release-q2"],
            ThreeVariationDemoMenu(),
            [
                new("development", true, "low", SplitEveryone("high", 30m, "low")),
                new("staging", true, "low", SplitEveryone("high", 50m, "low")),
            ]
        ),
        new(
            "beta-features",
            "Beta features",
            "Opt-in surface for admins and beta testers to preview unreleased features.",
            ["beta-program", "internal"],
            DefaultBooleanMenu(),
            [new("development", true, "off", ServeToRoles(["Admin", "Beta"], "on", "off"))]
        ),
        new(
            "maintenance-mode",
            "Maintenance mode",
            "Kill switch that disables write paths during planned maintenance windows.",
            ["ops", "killswitch"],
            DefaultBooleanMenu(),
            // Off, but ready: turning it on serves "on" to everyone.
            [new("development", false, "off", ServeToEveryone("on"))]
        ),
    ];

    /// <summary>No Rules: the Fallthrough serves <paramref name="variation"/> to everyone.</summary>
    private static RulesRollout ServeToEveryone(string variation) =>
        new([], new Serve(Variation: variation));

    /// <summary>No Rules: the Fallthrough splits everyone, <paramref name="percentage"/>% to <paramref name="variation"/>.</summary>
    private static RulesRollout SplitEveryone(
        string variation,
        decimal percentage,
        string otherwise
    ) =>
        new(
            [],
            new Serve(
                Split:
                [
                    new SplitEntry(variation, percentage),
                    new SplitEntry(otherwise, Serve.TotalWeight - percentage),
                ]
            )
        );

    /// <summary>One Rule, <c>roles in</c> <paramref name="roles"/>, serving <paramref name="variation"/>; the Fallthrough serves <paramref name="otherwise"/>.</summary>
    private static RulesRollout ServeToRoles(
        IReadOnlyList<string> roles,
        string variation,
        string otherwise
    ) =>
        new(
            [
                new Rule(
                    [
                        new Condition(
                            Condition.RolesAttribute,
                            Condition.InOperator,
                            [.. roles.Select(AttributeValue.FromString)]
                        ),
                    ],
                    new Serve(Variation: variation)
                ),
            ],
            new Serve(Variation: otherwise)
        );

    /// <summary>
    /// Inserts each demo Flag whose Key is free. With <paramref name="reset"/>, first deletes the seeded,
    /// non-archived Flags, so edited demo Flags return to their seeded state.
    /// </summary>
    public async Task SeedAsync(bool reset, CancellationToken ct = default)
    {
        string projectKey = Clean(Project.DefaultKey);
        Project? project = await projects.GetByKeyAsync(projectKey, ct);
        if (project is null)
        {
            logger.LogWarning(
                "Default Project '{Project}' not found - skipping demo flag definitions.",
                projectKey
            );
            return;
        }

        // Under the Project lock, like Flag create: an Environment created meanwhile either is read below or
        // waits and then gives these Flags their configs.
        int insertedCount = await projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                if (reset)
                {
                    logger.LogWarning(
                        "SEED_RESET=true - deleting seeded flag definitions before re-seeding."
                    );

                    // The configs go with them (ON DELETE CASCADE). Archived ones stay: their Keys are never reused.
                    await db
                        .FlagDefinitions.Where(f =>
                            f.ProjectId == project.Id
                            && !f.IsArchived
                            && EF.Property<bool>(f, FlagDefinitionConfiguration.IsSeededProperty)
                        )
                        .ExecuteDeleteAsync(ct);
                }

                IReadOnlyList<Environment> environments = await projects.GetEnvironmentsAsync(
                    project.Id,
                    ct
                );

                // Archived Keys included: a Key is never reused.
                List<string> takenKeys = await db
                    .FlagDefinitions.Where(f => f.ProjectId == project.Id)
                    .Select(f => f.Key)
                    .ToListAsync(ct);

                int inserted = 0;
                foreach (SeedFlagDefinition seed in FlagDefinitionManifest)
                {
                    string key = Clean(seed.Key);
                    if (takenKeys.Contains(key))
                    {
                        if (reset)
                        {
                            logger.LogWarning(
                                "Flag Key '{Key}' in Project '{Project}' is taken by a manual or archived flag - skipping.",
                                key,
                                projectKey
                            );
                        }
                        else if (logger.IsEnabled(LogLevel.Debug))
                        {
                            logger.LogDebug(
                                "Flag Key '{Key}' is taken in Project '{Project}' - skipping.",
                                key,
                                projectKey
                            );
                        }

                        continue;
                    }

                    (FlagDefinition flag, IReadOnlyList<AuditEntry> auditEntries) =
                        seed.ToFlagDefinition(project, environments);
                    EntityEntry<FlagDefinition> entry = await db.FlagDefinitions.AddAsync(flag, ct);
                    entry.Property(FlagDefinitionConfiguration.IsSeededProperty).CurrentValue =
                        true;
                    await db.AuditEntries.AddRangeAsync(auditEntries, ct);
                    inserted++;
                }

                await db.SaveChangesAsync(ct);
                return inserted;
            },
            ct
        );

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Seeded {Count} flag definition(s) in Project '{Project}'.",
                insertedCount,
                projectKey
            );
        }
    }

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

    private sealed record SeedFlagDefinition(
        string Key,
        string Name,
        string Description,
        IReadOnlyList<string> Tags,
        IReadOnlyList<Variation> Variations,
        IReadOnlyList<SeedConfig> Configs
    )
    {
        /// <summary>
        /// Builds the definition from cleaned input, as Flag create does, then applies each config through the
        /// same configure operation as the HTTP path (<see cref="EnvironmentConfigRules.TryConfigure"/>).
        /// Returns the audit entries the system caller leaves (#125): a <c>flag.created</c>, then one
        /// <c>flag.config.updated</c> per config set, from the default config to the seeded one, so the history
        /// explains how each Environment got configured.
        /// </summary>
        /// <exception cref="InvalidOperationException">The manifest names a config that operation rejects.</exception>
        public (FlagDefinition Flag, IReadOnlyList<AuditEntry> AuditEntries) ToFlagDefinition(
            Project project,
            IReadOnlyList<Environment> environments
        )
        {
            FlagDefinition flag = new(
                project,
                Clean(Key),
                Clean(Name),
                Variations,
                environments,
                FlagDescription.Normalize(InputSanitizer.Clean(Description)),
                FlagTags.Normalize(InputSanitizer.CleanCollection(Tags))
            );
            List<AuditEntry> auditEntries =
            [
                AuditTrail.FlagCreated(Caller.System, project.Key, flag),
            ];

            foreach (SeedConfig config in Configs)
            {
                Environment? environment = environments.FirstOrDefault(e =>
                    e.Key == config.Environment
                );
                if (environment is null)
                {
                    continue; // The Project has no such Environment; nothing to configure.
                }

                ConfigState before = AuditTrail.ConfigOf(flag.GetConfig(environment));
                using JsonDocument rollout = JsonDocument.Parse(config.Rollout.ToJson());
                IReadOnlyDictionary<string, string[]> errors = EnvironmentConfigRules.TryConfigure(
                    flag,
                    environment,
                    config.IsOn,
                    config.OffVariation,
                    rollout.RootElement
                );
                if (errors.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Seed Flag '{Key}' has an invalid config in '{config.Environment}': "
                            + string.Join(" ", errors.SelectMany(error => error.Value))
                    );
                }

                auditEntries.Add(
                    AuditTrail.ConfigUpdated(
                        Caller.System,
                        project.Key,
                        environment.Key,
                        flag.Key,
                        before,
                        AuditTrail.ConfigOf(flag.GetConfig(environment))
                    )
                );
            }

            return (flag, auditEntries);
        }
    }

    private sealed record SeedConfig(
        string Environment,
        bool IsOn,
        string OffVariation,
        Rollout Rollout
    );
}
