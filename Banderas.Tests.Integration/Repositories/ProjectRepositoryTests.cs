using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Banderas.Infrastructure.Seeding;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Integration.Repositories;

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
        using IServiceScope scope = _factory.Services.CreateScope();
        IProjectRepository repository =
            scope.ServiceProvider.GetRequiredService<IProjectRepository>();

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
        using IServiceScope scope = _factory.Services.CreateScope();
        IProjectRepository repository =
            scope.ServiceProvider.GetRequiredService<IProjectRepository>();
        Project project = (await repository.GetByKeyAsync("default"))!;

        await repository.AddEnvironmentAsync(new Environment(project, "staging", "Staging", false));

        DuplicateEnvironmentKeyException ex =
            await Should.ThrowAsync<DuplicateEnvironmentKeyException>(() =>
                repository.SaveChangesAsync()
            );
        ex.Message.ShouldContain("'default'", Case.Sensitive);
        ex.Message.ShouldContain("'staging'", Case.Sensitive);
    }

    [Fact]
    public async Task Seeder_RunTwice_KeepsOneDefaultProjectWithThreeEnvironmentsAsync()
    {
        using IServiceScope seederScope = _factory.Services.CreateScope();
        DatabaseSeeder seeder = seederScope.ServiceProvider.GetRequiredService<DatabaseSeeder>();

        await seeder.SeedAsync(reset: false);
        await seeder.SeedAsync(reset: true);

        using var repositories = new RepositoryScope(_factory.Services);
        List<Project> projects = await repositories.DbContext.Projects.ToListAsync();
        projects.Select(p => (p.Key, p.Name)).ShouldBe([("default", "Default")]);

        List<Environment> environments = await repositories
            .DbContext.Environments.OrderBy(e => e.Key)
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
