using Banderas.Domain.Entities;
using Banderas.Domain.Interfaces;
using Banderas.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Banderas.Tests.Integration.Fixtures;

/// <summary>
/// Owns one DI scope and the scoped persistence services resolved from it.
/// Dispose it (via <c>using</c>) to end the scope; the services must not be used after that.
/// </summary>
internal sealed class RepositoryScope : IDisposable
{
    private readonly IServiceScope _scope;

    public RepositoryScope(IServiceProvider services)
    {
        _scope = services.CreateScope();
        DbContext = _scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
        Repository = _scope.ServiceProvider.GetRequiredService<IBanderasRepository>();
        Projects = _scope.ServiceProvider.GetRequiredService<IProjectRepository>();
        Flags = _scope.ServiceProvider.GetRequiredService<IFlagDefinitionRepository>();
    }

    public BanderasDbContext DbContext { get; }

    public IBanderasRepository Repository { get; }

    public IProjectRepository Projects { get; }

    public IFlagDefinitionRepository Flags { get; }

    /// <summary>
    /// Persists <paramref name="flag"/> and clears the change tracker, so later reads
    /// in this scope hit the database instead of returning the tracked instance.
    /// </summary>
    public async Task SeedAsync(Flag flag)
    {
        DbContext.Flags.Add(flag);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
    }

    public void Dispose() => _scope.Dispose();
}
