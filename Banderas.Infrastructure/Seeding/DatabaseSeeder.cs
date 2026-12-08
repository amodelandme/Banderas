using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Banderas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;

namespace Banderas.Infrastructure.Seeding;

public sealed class DatabaseSeeder(BanderasDbContext db, ILogger<DatabaseSeeder> logger)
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

    /// <summary>
    /// The default Project and its Environments (key, Name, is production). Only
    /// <c>production</c> is marked as production.
    /// </summary>
    private static readonly (string Key, string Name, bool IsProduction)[] DefaultEnvironments =
    [
        ("development", "Development", false),
        ("staging", "Staging", false),
        ("production", "Production", true),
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

    public async Task SeedAsync(bool reset, CancellationToken ct = default)
    {
        await SeedDefaultProjectAsync(ct);

        if (reset)
        {
            await ResetSeedAsync(ct);
            return;
        }

        await SeedMissingAsync(ct);
    }

    /// <summary>
    /// Creates the default Project and its three Environments where they don't exist. Never deletes
    /// or changes existing ones, even on reset. Input goes through <see cref="InputSanitizer"/>
    /// because the seeder is a non-HTTP input surface.
    /// </summary>
    private async Task SeedDefaultProjectAsync(CancellationToken ct)
    {
        string projectKey = Clean(Project.DefaultKey);
        Project? project = await db.Projects.FirstOrDefaultAsync(p => p.Key == projectKey, ct);
        if (project is null)
        {
            project = new Project(projectKey, Clean("Default"));
            await db.Projects.AddAsync(project, ct);
        }

        Guid projectId = project.Id;
        List<string> existing = await db
            .Environments.Where(e => e.ProjectId == projectId)
            .Select(e => e.Key)
            .ToListAsync(ct);

        int insertedCount = 0;
        foreach ((string key, string name, bool isProduction) in DefaultEnvironments)
        {
            if (existing.Contains(Clean(key)))
            {
                continue;
            }

            await db.Environments.AddAsync(
                new Domain.Entities.Environment(project, Clean(key), Clean(name), isProduction),
                ct
            );
            insertedCount++;
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Seeded the default Project and {Count} Environment(s).",
                    insertedCount
                );
            }
        }
    }

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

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
            entry.Property("IsSeeded").CurrentValue = true;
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

        await db.Flags.Where(f => EF.Property<bool>(f, "IsSeeded")).ExecuteDeleteAsync(ct);

        int insertedCount = 0;

        foreach (SeedRecord record in SeedManifest)
        {
            bool manualSlotOccupied = await db.Flags.AnyAsync(
                f =>
                    f.Name == record.Name
                    && f.Environment == record.Environment
                    && !f.IsArchived
                    && !EF.Property<bool>(f, "IsSeeded"),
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
            entry.Property("IsSeeded").CurrentValue = true;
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
}
