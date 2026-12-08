using Banderas.Domain.Entities;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Domain.Interfaces;

/// <summary>Persistence for Projects and their Environments. Lookups are by key.</summary>
public interface IProjectRepository
{
    /// <summary>All Projects, ordered by key.</summary>
    Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken ct = default);

    /// <summary>The Project with <paramref name="projectKey"/>, or <see langword="null"/>. Read-only.</summary>
    Task<Project?> GetByKeyAsync(string projectKey, CancellationToken ct = default);

    Task<bool> ExistsAsync(string projectKey, CancellationToken ct = default);

    /// <summary>The Project's Environments, ordered by creation time.</summary>
    Task<IReadOnlyList<Environment>> GetEnvironmentsAsync(
        Guid projectId,
        CancellationToken ct = default
    );

    Task<bool> EnvironmentExistsAsync(
        Guid projectId,
        string environmentKey,
        CancellationToken ct = default
    );

    Task AddAsync(Project project, CancellationToken ct = default);

    Task AddEnvironmentAsync(Environment environment, CancellationToken ct = default);

    /// <summary>
    /// Saves pending changes. A unique-key race that slips past the exists checks surfaces as
    /// <see cref="Exceptions.DuplicateProjectKeyException"/> or
    /// <see cref="Exceptions.DuplicateEnvironmentKeyException"/>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}
