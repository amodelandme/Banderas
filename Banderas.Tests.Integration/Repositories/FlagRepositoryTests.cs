using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Interfaces;
using Banderas.Domain.ValueObjects;
using Banderas.Infrastructure.Persistence;
using Banderas.Tests.Integration.Fixtures;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Banderas.Tests.Integration.Repositories;

[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagRepositoryTests(BanderasApiFactory factory) : IntegrationTestBase(factory)
{
    private readonly BanderasApiFactory _factory = factory;

    [Fact]
    public async Task GetByNameReadOnly_ReturnsUntrackedFlagAsync()
    {
        // Arrange
        using IServiceScope scope = _factory.Services.CreateScope();
        BanderasDbContext dbContext = scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository =
            scope.ServiceProvider.GetRequiredService<IBanderasRepository>();
        var flag = new Flag(
            "read-only-repository-test",
            EnvironmentType.Development,
            isEnabled: false,
            RolloutStrategy.None,
            strategyConfig: StrategyConfig.Create(RolloutStrategy.None, "{}"),
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );
        dbContext.Flags.Add(flag);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        // Act
        Flag? result = await repository.GetByNameReadOnlyAsync(flag.Name, flag.Environment);

        // Assert
        result.Should().NotBeNull();
        result!.Name.Should().Be(flag.Name);
        result.Environment.Should().Be(flag.Environment);
        dbContext.ChangeTracker.Entries<Flag>().Should().BeEmpty();
    }

    [Fact]
    public async Task GetByNameForUpdateAsync_ReturnsModifiedTrackedFlagAsync()
    {
        //Arange
        using IServiceScope scope1 = _factory.Services.CreateScope();
        BanderasDbContext dbContext1 =
            scope1.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository1 =
            scope1.ServiceProvider.GetRequiredService<IBanderasRepository>();

        var config = StrategyConfig.Create(RolloutStrategy.None, "{}");

        var flag = new Flag(
            "modify-flag-repository-test",
            EnvironmentType.Development,
            isEnabled: true,
            RolloutStrategy.None,
            strategyConfig: config,
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );

        dbContext1.Add(flag);
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        //Act
        Flag? flagToModify = await repository1.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );

        flagToModify!.Should().NotBeNull("the flag was persisted during Arrange");
        dbContext1.Entry(flagToModify!).State.Should().Be(EntityState.Unchanged);

        flagToModify.Reconfigure(isEnabled: false, RolloutStrategy.None, strategyConfig: config);

        await dbContext1.SaveChangesAsync();

        //Assert
        using IServiceScope scope2 = _factory.Services.CreateScope();
        BanderasDbContext dbContext2 =
            scope2.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository2 =
            scope2.ServiceProvider.GetRequiredService<IBanderasRepository>();

        Flag? result = await repository2.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );

        result.Should().NotBeNull();
        result!.Name.Should().Be(flag.Name);
        result.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task GetByNameForUpdateAsync_ArchivedFlag_PersistsToDatabaseAsync()
    {
        using IServiceScope scope1 = _factory.Services.CreateScope();
        BanderasDbContext dbContext1 =
            scope1.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository1 =
            scope1.ServiceProvider.GetRequiredService<IBanderasRepository>();

        var config = StrategyConfig.Create(RolloutStrategy.None, "{}");

        var flag = new Flag(
            "flag-archive-persistence-test",
            EnvironmentType.Development,
            isEnabled: true,
            RolloutStrategy.None,
            strategyConfig: config,
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );

        flag.IsArchived.Should().BeFalse();

        dbContext1.Add(flag);
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        Flag? retrievedFlag = await repository1.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );
        retrievedFlag.Should().NotBeNull();

        retrievedFlag!.Archive();
        await dbContext1.SaveChangesAsync();

        using IServiceScope scope2 = _factory.Services.CreateScope();
        BanderasDbContext dbContext2 =
            scope2.ServiceProvider.GetRequiredService<BanderasDbContext>();

        Flag? result = await dbContext2.Flags.FirstOrDefaultAsync(f =>
            f.Name == retrievedFlag.Name && f.Environment == retrievedFlag.Environment
        );

        result.Should().NotBeNull();
        result!.Name.Should().Be(retrievedFlag.Name);
        result.IsArchived.Should().BeTrue();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_MismatchedEnvironment_ReturnsNullAsync()
    {
        using IServiceScope scope1 = _factory.Services.CreateScope();
        BanderasDbContext dbContext1 =
            scope1.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository1 =
            scope1.ServiceProvider.GetRequiredService<IBanderasRepository>();

        var config = StrategyConfig.Create(RolloutStrategy.None, "{}");

        var flag = new Flag(
            "flag-environment-mismatch-test",
            EnvironmentType.Production,
            isEnabled: true,
            RolloutStrategy.None,
            strategyConfig: config,
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );

        dbContext1.Add(flag);
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        Flag? mismatchedEnvironmentFlag = await repository1.GetByNameReadOnlyAsync(
            flag.Name,
            EnvironmentType.Development
        );

        mismatchedEnvironmentFlag.Should().BeNull();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_MismatchedName_ReturnsNullAsync()
    {
        using IServiceScope scope1 = _factory.Services.CreateScope();
        BanderasDbContext dbContext1 =
            scope1.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository1 =
            scope1.ServiceProvider.GetRequiredService<IBanderasRepository>();

        var config = StrategyConfig.Create(RolloutStrategy.None, "{}");

        var flag = new Flag(
            "flag-name-mismatch-test",
            EnvironmentType.Development,
            isEnabled: true,
            RolloutStrategy.None,
            strategyConfig: config,
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );

        dbContext1.Add(flag);
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        Flag? mismatchedNameFlag = await repository1.GetByNameReadOnlyAsync(
            "DifferentName",
            EnvironmentType.Development
        );

        mismatchedNameFlag.Should().BeNull();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_ArchivedFlag_ReturnsNullAsync()
    {
        using IServiceScope scope1 = _factory.Services.CreateScope();
        BanderasDbContext dbContext1 =
            scope1.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository1 =
            scope1.ServiceProvider.GetRequiredService<IBanderasRepository>();

        var config = StrategyConfig.Create(RolloutStrategy.None, "{}");

        var flag = new Flag(
            "flag-archive-filter-test",
            EnvironmentType.Development,
            isEnabled: true,
            RolloutStrategy.None,
            strategyConfig: config,
            variations:
            [
                new("off", VariationKind.Boolean, "false"),
                new("on", VariationKind.Boolean, "true"),
            ]
        );

        flag.IsArchived.Should().BeFalse();

        dbContext1.Add(flag);
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        Flag? retrievedFlag = await repository1.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );
        retrievedFlag.Should().NotBeNull();

        retrievedFlag!.Archive();
        await dbContext1.SaveChangesAsync();
        dbContext1.ChangeTracker.Clear();

        using IServiceScope scope2 = _factory.Services.CreateScope();
        BanderasDbContext dbContext2 =
            scope2.ServiceProvider.GetRequiredService<BanderasDbContext>();
        IBanderasRepository repository2 =
            scope2.ServiceProvider.GetRequiredService<IBanderasRepository>();

        Flag? flagToCheck = await dbContext2.Flags.FirstOrDefaultAsync(f =>
            f.Name == retrievedFlag.Name && f.Environment == retrievedFlag.Environment
        );

        flagToCheck.Should().NotBeNull();
        flagToCheck.IsArchived.Should().BeTrue();

        Flag? result = await repository2.GetByNameReadOnlyAsync(
            flagToCheck.Name,
            EnvironmentType.Development
        );

        result.Should().BeNull();
    }
}
