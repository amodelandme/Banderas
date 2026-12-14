using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Infrastructure.Persistence.DataMigrations;
using Banderas.Domain.Entities;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

/// <summary>
/// A fresh install has the default Project wherever the schema is applied (#87), not only where the
/// Development-only DatabaseSeeder runs. EF Core runs the seeding delegates after migrations:
/// MigrateAsync runs the async one, and Migrate, <c>dotnet ef database update</c> and migration bundles
/// run the sync one.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class DefaultProjectSeedingTests(BanderasApiFactory factory)
{
    [Fact]
    public async Task MigrateAsync_OnAFreshDatabase_CreatesTheDefaultProjectAsync()
    {
        await using BanderasDbContext db = CreateContextForFreshDatabase();
        try
        {
            await db.Database.MigrateAsync();

            await AssertDefaultProjectAsync(db);
            await AssertAuditedBySystemAsync(db);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Migrate_TheSyncPathToolsUse_CreatesTheDefaultProjectOnceAsync()
    {
        await using BanderasDbContext db = CreateContextForFreshDatabase();
        try
        {
            db.Database.Migrate();
            db.Database.Migrate(); // seeding runs again even with nothing to apply

            await AssertDefaultProjectAsync(db);
            await AssertAuditedBySystemAsync(db); // once: the second run added no rows
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private BanderasDbContext CreateContextForFreshDatabase()
    {
        using var scope = new RepositoryScope(factory.Services);
        string shared = scope.DbContext.Database.GetConnectionString()!;
        string fresh = new NpgsqlConnectionStringBuilder(shared)
        {
            Database = $"seeding_{Guid.NewGuid():N}",
        }.ConnectionString;

        return new BanderasDbContext(
            new DbContextOptionsBuilder<BanderasDbContext>()
                .UseNpgsql(fresh)
                .UseMigrationDataSteps()
                .Options
        );
    }

    /// <summary>One entry by the system caller for each row seeding added (#125).</summary>
    private static async Task AssertAuditedBySystemAsync(BanderasDbContext db)
    {
        List<AuditEntry> entries = await db
            .AuditEntries.AsNoTracking()
            .OrderBy(e => e.Id)
            .ToListAsync();
        entries
            .Select(e => (e.Action, e.ProjectKey, e.EnvironmentKey, e.Target))
            .ShouldBe([
                ("project.created", "default", null, "default"),
                ("environment.created", "default", "development", "development"),
                ("environment.created", "default", "staging", "staging"),
                ("environment.created", "default", "production", "production"),
            ]);
        entries.ShouldAllBe(e => e.ActorId == "system" && e.ActorName == "System");
    }

    private static async Task AssertDefaultProjectAsync(BanderasDbContext db)
    {
        List<Project> projects = await db.Projects.AsNoTracking().ToListAsync();
        projects.Select(p => (p.Key, p.Name)).ShouldBe([("default", "Default")]);

        var environments = await db
            .Environments.AsNoTracking()
            .OrderBy(e => e.Key)
            .Select(e => new
            {
                e.Key,
                e.Name,
                e.IsProduction,
            })
            .ToListAsync();
        environments
            .Select(e => (e.Key, e.Name, e.IsProduction))
            .ShouldBe([
                ("development", "Development", false),
                ("production", "Production", true),
                ("staging", "Staging", false),
            ]);
    }
}
