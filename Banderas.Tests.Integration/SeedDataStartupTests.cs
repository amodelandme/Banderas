using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Infrastructure.Persistence;
using Banderas.Infrastructure.Seeding;
using Banderas.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class SeedDataStartupTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApplicationStartup_SeedsBaselineFlagsAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using IServiceScope scope = factory.Services.CreateScope();
            BanderasDbContext dbContext =
                scope.ServiceProvider.GetRequiredService<BanderasDbContext>();

            List<Flag> seededFlags = await dbContext
                .Flags.Where(f => EF.Property<bool>(f, "IsSeeded"))
                .OrderBy(f => f.Environment)
                .ThenBy(f => f.Name)
                .ToListAsync();

            seededFlags.Count.ShouldBe(6);
            seededFlags
                .Select(flag => (flag.Name, flag.Environment))
                .ShouldBe(
                    [
                        ("beta-features", EnvironmentType.Development),
                        ("dark-mode", EnvironmentType.Development),
                        ("maintenance-mode", EnvironmentType.Development),
                        ("new-dashboard", EnvironmentType.Development),
                        ("dark-mode", EnvironmentType.Staging),
                        ("new-dashboard", EnvironmentType.Staging),
                    ],
                    ignoreOrder: true
                );
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task SeedReset_DoesNotDeleteManuallyCreatedFlagsAsync()
    {
        var factory = new Fixtures.BanderasApiFactory();
        await factory.InitializeAsync();

        try
        {
            using IServiceScope scope = factory.Services.CreateScope();
            BanderasDbContext dbContext =
                scope.ServiceProvider.GetRequiredService<BanderasDbContext>();

            // Insert a manual flag in a slot not occupied by the seed manifest.
            Flag manualFlag = FlagBuilder.Build(
                name: "manual-only",
                environment: EnvironmentType.Production,
                isEnabled: true
            );
            await dbContext.Flags.AddAsync(manualFlag);
            await dbContext.SaveChangesAsync();

            DatabaseSeeder seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync(reset: true);

            Flag? survivor = await dbContext
                .Flags.AsNoTracking()
                .SingleOrDefaultAsync(f =>
                    f.Name == "manual-only" && f.Environment == EnvironmentType.Production
                );

            survivor.ShouldNotBeNull();

            int seededCount = await dbContext
                .Flags.Where(f => EF.Property<bool>(f, "IsSeeded"))
                .CountAsync();
            seededCount.ShouldBe(6);

            int manualCount = await dbContext
                .Flags.Where(f => !EF.Property<bool>(f, "IsSeeded"))
                .CountAsync();
            manualCount.ShouldBe(1);
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }
}
