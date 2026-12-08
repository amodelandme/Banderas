using System.Reflection;
using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Infrastructure.Migrations;
using Banderas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Infrastructure.Seeding;

/// <summary>
/// Creates the default Project and its three Environments wherever the schema is applied, so every
/// install has them, not only Development. It runs through EF Core's seeding delegates: after
/// <c>MigrateAsync</c> (async), and after <c>Migrate</c>, <c>dotnet ef database update</c> and
/// migration bundles (sync). Demo Flags stay in the Development-only <see cref="DatabaseSeeder"/>.
/// </summary>
/// <remarks>
/// EF Core runs seeding after every migration operation, even when nothing was applied, and inside the
/// migration lock. It only adds what is missing and never changes or deletes existing rows.
/// </remarks>
public static class DefaultProjectSeeding
{
    /// <summary>The default Project's Environments. Only <c>production</c> is marked as production.</summary>
    private static readonly (string Key, string Name, bool IsProduction)[] DefaultEnvironments =
    [
        ("development", "Development", false),
        ("staging", "Staging", false),
        ("production", "Production", true),
    ];

    /// <summary>The migration that creates the tables this seeding writes to.</summary>
    private static readonly string RequiredMigrationId = typeof(AddProjectsAndEnvironments)
        .GetCustomAttribute<MigrationAttribute>()!
        .Id;

    /// <summary>Registers the default-Project seeding as both EF Core seeding delegates.</summary>
    /// <returns>The same builder, so the generic builder's <c>Options</c> keep their type.</returns>
    public static TBuilder UseDefaultProjectSeeding<TBuilder>(this TBuilder options)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(options);

        // EF Core tools and bundles call only the sync delegate. They have no synchronization context,
        // so blocking on the async implementation is safe and keeps one copy of the logic.
        options
            .UseSeeding(
                (context, _) =>
                    SeedAsync((BanderasDbContext)context, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult()
            )
            .UseAsyncSeeding((context, _, ct) => SeedAsync((BanderasDbContext)context, ct));
        return options;
    }

    private static async Task SeedAsync(BanderasDbContext db, CancellationToken ct)
    {
        // Seeding also runs after a downgrade, possibly to before the tables existed.
        IEnumerable<string> applied = await db.Database.GetAppliedMigrationsAsync(ct);
        if (!applied.Contains(RequiredMigrationId))
        {
            return;
        }

        // A non-HTTP input surface: clean its own input.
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

        foreach ((string key, string name, bool isProduction) in DefaultEnvironments)
        {
            if (!existing.Contains(Clean(key)))
            {
                await db.Environments.AddAsync(
                    new Environment(project, Clean(key), Clean(name), isProduction),
                    ct
                );
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;
}
