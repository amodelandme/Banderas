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
        Projects = _scope.ServiceProvider.GetRequiredService<IProjectRepository>();
        Flags = _scope.ServiceProvider.GetRequiredService<IFlagDefinitionRepository>();
    }

    public BanderasDbContext DbContext { get; }

    public IProjectRepository Projects { get; }

    public IFlagDefinitionRepository Flags { get; }

    public void Dispose() => _scope.Dispose();
}
