using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Interfaces;
using Banderas.Domain.ValueObjects;
using Banderas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using Environment = Banderas.Domain.Entities.Environment;
using EveryoneRollout = Banderas.Evaluation.EveryoneRollout;
using PercentageRollout = Banderas.Evaluation.PercentageRollout;
using RolesRollout = Banderas.Evaluation.RolesRollout;
using Rollout = Banderas.Evaluation.Rollout;
using RolloutParseResult = Banderas.Evaluation.RolloutParseResult;

namespace Banderas.Infrastructure.Seeding;

/// <summary>
/// Development-only demo data. It seeds the demo Flags twice while both models exist: as old-model
/// <see cref="Flag"/> rows for <c>/api/flags</c>, and as flag definitions with per-Environment configs in the
/// default Project for <c>/api/v1</c>. #94 removes the old rows.
/// </summary>
public sealed class DatabaseSeeder(
    BanderasDbContext db,
    IProjectRepository projects,
    ILogger<DatabaseSeeder> logger
)
{
    /// <summary>
    /// Default boolean variation menu shared by the migration backfill and most
    /// seed flags. Defined here as the single source of truth so the seeder and
    /// the migration stay in lockstep.
    /// </summary>
    private static IReadOnlyList<Variation> DefaultBooleanMenu() =>
        [new("off", VariationKind.Boolean, "false"), new("on", VariationKind.Boolean, "true")];

    /// <summary>
    /// Three-variation demo menu used by exactly one seed flag
    /// (<c>new-dashboard</c> in Development) so smoke-test and the dev-loop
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

    private static readonly SeedRecord[] SeedManifest =
    [
        new(
            "dark-mode",
            EnvironmentType.Development,
            true,
            RolloutStrategy.None,
            "{}",
            "Toggles the dark theme across the web app.",
            ["squad-ui", "theme"],
            DefaultBooleanMenu()
        ),
        new(
            "new-dashboard",
            EnvironmentType.Development,
            true,
            RolloutStrategy.Percentage,
            """{"percentage":30}""",
            "Gradual rollout of the redesigned analytics dashboard.",
            ["squad-analytics", "release-q2"],
            ThreeVariationDemoMenu()
        ),
        new(
            "beta-features",
            EnvironmentType.Development,
            true,
            RolloutStrategy.RoleBased,
            """{"roles":["Admin","Beta"]}""",
            "Opt-in surface for admins and beta testers to preview unreleased features.",
            ["beta-program", "internal"],
            DefaultBooleanMenu()
        ),
        new(
            "maintenance-mode",
            EnvironmentType.Development,
            false,
            RolloutStrategy.None,
            "{}",
            "Kill switch that disables write paths during planned maintenance windows.",
            ["ops", "killswitch"],
            DefaultBooleanMenu()
        ),
        new(
            "dark-mode",
            EnvironmentType.Staging,
            true,
            RolloutStrategy.None,
            "{}",
            "Toggles the dark theme across the web app.",
            ["squad-ui", "theme"],
            DefaultBooleanMenu()
        ),
        new(
            "new-dashboard",
            EnvironmentType.Staging,
            true,
            RolloutStrategy.Percentage,
            """{"percentage":50}""",
            "Widened staging rollout of the redesigned analytics dashboard.",
            ["squad-analytics", "release-q2", "staging-canary"],
            DefaultBooleanMenu()
        ),
    ];

    /// <summary>
    /// The demo Flags in the new shape: one definition per Flag, with a config in each Environment the old
    /// rows named. Every other Environment keeps the default config (off, serving the first Variation).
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
                new("development", true, "off", new EveryoneRollout("on")),
                new("staging", true, "off", new EveryoneRollout("on")),
            ]
        ),
        new(
            "new-dashboard",
            "New dashboard",
            "Gradual rollout of the redesigned analytics dashboard.",
            ["squad-analytics", "release-q2"],
            ThreeVariationDemoMenu(),
            [
                new("development", true, "low", new PercentageRollout(30m, "high", "low")),
                new("staging", true, "low", new PercentageRollout(50m, "high", "low")),
            ]
        ),
        new(
            "beta-features",
            "Beta features",
            "Opt-in surface for admins and beta testers to preview unreleased features.",
            ["beta-program", "internal"],
            DefaultBooleanMenu(),
            [new("development", true, "off", new RolesRollout(["Admin", "Beta"], "on", "off"))]
        ),
        new(
            "maintenance-mode",
            "Maintenance mode",
            "Kill switch that disables write paths during planned maintenance windows.",
            ["ops", "killswitch"],
            DefaultBooleanMenu(),
            // Off, but ready: turning it on serves "on" to everyone.
            [new("development", false, "off", new EveryoneRollout("on"))]
        ),
    ];

    public async Task SeedAsync(bool reset, CancellationToken ct = default)
    {
        if (reset)
        {
            await ResetSeedAsync(ct);
        }
        else
        {
            await SeedMissingAsync(ct);
        }

        await SeedFlagDefinitionsAsync(reset, ct);
    }

    private async Task SeedFlagDefinitionsAsync(bool reset, CancellationToken ct)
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

                    EntityEntry<FlagDefinition> entry = await db.FlagDefinitions.AddAsync(
                        seed.ToFlagDefinition(project, environments),
                        ct
                    );
                    entry.Property(FlagDefinitionConfiguration.IsSeededProperty).CurrentValue =
                        true;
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

    /// <summary>Empty after cleaning means no description, as in Flag create.</summary>
    private static string? CleanDescription(string description)
    {
        string? cleaned = InputSanitizer.Clean(description);
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private async Task SeedMissingAsync(CancellationToken ct)
    {
        int insertedCount = 0;

        foreach (SeedRecord record in SeedManifest)
        {
            bool slotOccupied = await db.Flags.AnyAsync(
                f => f.Name == record.Name && f.Environment == record.Environment && !f.IsArchived,
                ct
            );

            if (slotOccupied)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug(
                        "Seed slot '{Name}' ({Environment}) is occupied - skipping.",
                        record.Name,
                        record.Environment
                    );
                }

                continue;
            }

            EntityEntry<Flag> entry = await db.Flags.AddAsync(record.ToFlag(), ct);
            entry.Property(FlagConfiguration.IsSeededProperty).CurrentValue = true;
            insertedCount++;
        }

        if (insertedCount == 0)
        {
            logger.LogInformation("Seeding skipped - all seed slots are occupied.");
            return;
        }

        await db.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Seeded {Count} flag(s).", insertedCount);
        }
    }

    private async Task ResetSeedAsync(CancellationToken ct)
    {
        logger.LogWarning("SEED_RESET=true - deleting all seeded records before re-seeding.");

        await db
            .Flags.Where(f => EF.Property<bool>(f, FlagConfiguration.IsSeededProperty))
            .ExecuteDeleteAsync(ct);

        int insertedCount = 0;

        foreach (SeedRecord record in SeedManifest)
        {
            bool manualSlotOccupied = await db.Flags.AnyAsync(
                f =>
                    f.Name == record.Name
                    && f.Environment == record.Environment
                    && !f.IsArchived
                    && !EF.Property<bool>(f, FlagConfiguration.IsSeededProperty),
                ct
            );

            if (manualSlotOccupied)
            {
                logger.LogWarning(
                    "Seed slot '{Name}' ({Environment}) is occupied by a manual flag - skipping. Delete the manual flag and re-run SEED_RESET=true to restore this baseline slot.",
                    record.Name,
                    record.Environment
                );
                continue;
            }

            EntityEntry<Flag> entry = await db.Flags.AddAsync(record.ToFlag(), ct);
            entry.Property(FlagConfiguration.IsSeededProperty).CurrentValue = true;
            insertedCount++;
        }

        await db.SaveChangesAsync(ct);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Re-seeded {Count} flag(s).", insertedCount);
        }
    }

    private sealed record SeedRecord(
        string Name,
        EnvironmentType Environment,
        bool IsEnabled,
        RolloutStrategy StrategyType,
        string StrategyConfig,
        string? Description,
        IReadOnlyList<string>? Tags,
        IReadOnlyList<Variation> Variations
    )
    {
        public Flag ToFlag()
        {
            var config = new StrategyConfig(StrategyType, StrategyConfig);
            return new Flag(
                Name,
                Environment,
                IsEnabled,
                StrategyType,
                config,
                Variations,
                Description,
                Tags
            );
        }
    }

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
        /// Builds the definition from cleaned input, as Flag create does, then applies each config after the
        /// engine has validated its rollout against the menu.
        /// </summary>
        /// <exception cref="InvalidOperationException">The manifest names a rollout the engine rejects.</exception>
        public FlagDefinition ToFlagDefinition(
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
                CleanDescription(Description),
                [
                    .. InputSanitizer
                        .CleanCollection(Tags)
                        .Select(t => t.ToLowerInvariant())
                        .Distinct(),
                ]
            );

            string[] menu = [.. Variations.Select(v => v.Key)];
            foreach (SeedConfig config in Configs)
            {
                Environment? environment = environments.FirstOrDefault(e =>
                    e.Key == config.Environment
                );
                if (environment is null)
                {
                    continue; // The Project has no such Environment; nothing to configure.
                }

                RolloutParseResult rollout = Rollout.Parse(config.Rollout.ToJson(), menu);
                if (rollout.Rollout is null)
                {
                    throw new InvalidOperationException(
                        $"Seed Flag '{Key}' has an invalid rollout in '{config.Environment}': "
                            + string.Join(" ", rollout.Errors)
                    );
                }

                flag.Configure(
                    environment,
                    config.IsOn,
                    config.OffVariation,
                    rollout.Rollout.ToJson()
                );
            }

            return flag;
        }
    }

    private sealed record SeedConfig(
        string Environment,
        bool IsOn,
        string OffVariation,
        Rollout Rollout
    );
}
