using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Shouldly;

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
        using var scope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "read-only-repository-test",
            environment: EnvironmentType.Development,
            isEnabled: false
        );
        await scope.SeedAsync(flag);

        // Act
        Flag? result = await scope.Repository.GetByNameReadOnlyAsync(flag.Name, flag.Environment);

        // Assert
        result.ShouldNotBeNull();
        result!.Name.ShouldBe(flag.Name);
        result.Environment.ShouldBe(flag.Environment);
        scope.DbContext.ChangeTracker.Entries<Flag>().ShouldBeEmpty();
    }

    [Fact]
    public async Task GetByNameForUpdateAsync_ReturnsModifiedTrackedFlagAsync()
    {
        // Arrange
        using var writeScope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "modify-flag-repository-test",
            environment: EnvironmentType.Development,
            isEnabled: true
        );
        await writeScope.SeedAsync(flag);

        // Act
        Flag? flagToModify = await writeScope.Repository.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );

        flagToModify.ShouldNotBeNull("the flag was persisted during Arrange");
        writeScope.DbContext.Entry(flagToModify!).State.ShouldBe(EntityState.Unchanged);

        flagToModify!.Reconfigure(
            isEnabled: false,
            RolloutStrategy.None,
            strategyConfig: flagToModify.StrategyConfig
        );

        await writeScope.DbContext.SaveChangesAsync();

        // Assert
        using var readScope = new RepositoryScope(_factory.Services);
        Flag? result = await readScope.Repository.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );

        result.ShouldNotBeNull();
        result!.Name.ShouldBe(flag.Name);
        result.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task GetByNameForUpdateAsync_ArchivedFlag_PersistsToDatabaseAsync()
    {
        using var writeScope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "flag-archive-persistence-test",
            environment: EnvironmentType.Development
        );

        flag.IsArchived.ShouldBeFalse();

        await writeScope.SeedAsync(flag);

        Flag? retrievedFlag = await writeScope.Repository.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );
        retrievedFlag.ShouldNotBeNull();

        retrievedFlag!.Archive();
        await writeScope.DbContext.SaveChangesAsync();

        using var readScope = new RepositoryScope(_factory.Services);
        Flag? result = await readScope.DbContext.Flags.FirstOrDefaultAsync(f =>
            f.Name == retrievedFlag.Name && f.Environment == retrievedFlag.Environment
        );

        result.ShouldNotBeNull();
        result!.Name.ShouldBe(retrievedFlag.Name);
        result.IsArchived.ShouldBeTrue();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_MismatchedEnvironment_ReturnsNullAsync()
    {
        using var scope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "flag-environment-mismatch-test",
            environment: EnvironmentType.Production
        );
        await scope.SeedAsync(flag);

        Flag? mismatchedEnvironmentFlag = await scope.Repository.GetByNameReadOnlyAsync(
            flag.Name,
            EnvironmentType.Development
        );

        mismatchedEnvironmentFlag.ShouldBeNull();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_MismatchedName_ReturnsNullAsync()
    {
        using var scope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "flag-name-mismatch-test",
            environment: EnvironmentType.Development
        );
        await scope.SeedAsync(flag);

        Flag? mismatchedNameFlag = await scope.Repository.GetByNameReadOnlyAsync(
            "DifferentName",
            EnvironmentType.Development
        );

        mismatchedNameFlag.ShouldBeNull();
    }

    [Fact]
    public async Task GetByNameReadOnlyAsync_ArchivedFlag_ReturnsNullAsync()
    {
        using var writeScope = new RepositoryScope(_factory.Services);
        Flag flag = FlagBuilder.Build(
            name: "flag-archive-filter-test",
            environment: EnvironmentType.Development
        );

        flag.IsArchived.ShouldBeFalse();

        await writeScope.SeedAsync(flag);

        Flag? retrievedFlag = await writeScope.Repository.GetByNameForUpdateAsync(
            flag.Name,
            EnvironmentType.Development
        );
        retrievedFlag.ShouldNotBeNull();

        retrievedFlag!.Archive();
        await writeScope.DbContext.SaveChangesAsync();
        writeScope.DbContext.ChangeTracker.Clear();

        using var readScope = new RepositoryScope(_factory.Services);
        Flag? flagToCheck = await readScope.DbContext.Flags.FirstOrDefaultAsync(f =>
            f.Name == retrievedFlag.Name && f.Environment == retrievedFlag.Environment
        );

        flagToCheck.ShouldNotBeNull();
        flagToCheck.IsArchived.ShouldBeTrue();

        Flag? result = await readScope.Repository.GetByNameReadOnlyAsync(
            flagToCheck.Name,
            EnvironmentType.Development
        );

        result.ShouldBeNull();
    }
}
