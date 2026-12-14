using System.Reflection;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Banderas.Api.Infrastructure.Persistence.DataMigrations;

/// <summary>
/// The data steps that run wherever the schema is applied, after the schema migrations, through EF Core's seeding
/// delegates: after <c>MigrateAsync</c> (async), and after <c>Migrate</c>, <c>dotnet ef database update</c> and
/// migration bundles (sync). In order: <see cref="DefaultProjectSeeding"/>, then
/// <see cref="LegacyRolloutConversion"/>.
/// </summary>
/// <remarks>
/// EF Core runs seeding after every migration operation, even when nothing was applied, and inside the migration
/// lock, so two instances starting together run the steps one after the other. Each step is idempotent: it only
/// adds or converts what is still missing.
/// </remarks>
public static class MigrationDataSteps
{
    /// <summary>Registers the data steps as both EF Core seeding delegates.</summary>
    /// <returns>The same builder, so the generic builder's <c>Options</c> keep their type.</returns>
    public static TBuilder UseMigrationDataSteps<TBuilder>(this TBuilder options)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(options);

        // EF Core tools and bundles call only the sync delegate. They have no synchronization context,
        // so blocking on the async implementation is safe and keeps one copy of the logic.
        options
            .UseSeeding(
                (context, _) =>
                    RunAsync((BanderasDbContext)context, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult()
            )
            .UseAsyncSeeding((context, _, ct) => RunAsync((BanderasDbContext)context, ct));
        return options;
    }

    private static async Task RunAsync(BanderasDbContext db, CancellationToken ct)
    {
        // Read once: each step checks the migration that creates its tables is applied, as seeding also runs
        // after a downgrade.
        string[] applied = [.. await db.Database.GetAppliedMigrationsAsync(ct)];
        await DefaultProjectSeeding.SeedAsync(db, applied, ct);
        await LegacyRolloutConversion.ConvertAsync(db, applied, ct);
    }

    /// <summary>The ID <c>__EFMigrationsHistory</c> records for <typeparamref name="TMigration"/>.</summary>
    internal static string MigrationId<TMigration>()
        where TMigration : Migration =>
        typeof(TMigration).GetCustomAttribute<MigrationAttribute>()!.Id;
}
