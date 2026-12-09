using Banderas.Api.Infrastructure.Persistence;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

/// <summary>
/// The database's unique indexes back the service's exists checks: a request that races past the
/// check still gets the 409 exception, not a 500.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ProjectRepositoryTests(BanderasApiFactory factory)
    : IntegrationTestBase(factory)
{
    private readonly BanderasApiFactory _factory = factory;

    [Fact]
    public async Task SaveChanges_WhenProjectKeyIsTaken_ThrowsDuplicateProjectKeyAsync()
    {
        using var scope = new RepositoryScope(_factory.Services);
        ProjectRepository repository = scope.Projects;

        await repository.AddAsync(new Project("default", "Racing Duplicate"));

        DuplicateProjectKeyException ex = await Should.ThrowAsync<DuplicateProjectKeyException>(
            () =>
                repository.SaveChangesAsync()
        );
        ex.Message.ShouldContain("'default'", Case.Sensitive);
    }

    [Fact]
    public async Task SaveChanges_WhenEnvironmentKeyIsTakenInProject_ThrowsDuplicateEnvironmentKeyAsync()
    {
        using var scope = new RepositoryScope(_factory.Services);
        ProjectRepository repository = scope.Projects;
        Project project = (await repository.GetByKeyAsync("default"))!;

        await repository.AddEnvironmentAsync(new Environment(project, "staging", "Staging", false));

        DuplicateEnvironmentKeyException ex =
            await Should.ThrowAsync<DuplicateEnvironmentKeyException>(() =>
                repository.SaveChangesAsync()
            );
        ex.Message.ShouldContain("'default'", Case.Sensitive);
        ex.Message.ShouldContain("'staging'", Case.Sensitive);
    }
}
