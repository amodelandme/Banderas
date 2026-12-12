using Banderas.Api.Infrastructure.Persistence;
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
        Projects = _scope.ServiceProvider.GetRequiredService<ProjectRepository>();
        Flags = _scope.ServiceProvider.GetRequiredService<FlagDefinitionRepository>();
        Audit = _scope.ServiceProvider.GetRequiredService<AuditRepository>();
    }

    public BanderasDbContext DbContext { get; }

    public ProjectRepository Projects { get; }

    public FlagDefinitionRepository Flags { get; }

    public AuditRepository Audit { get; }

    public void Dispose() => _scope.Dispose();
}
