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

    /// <summary>The Project with <paramref name="projectKey"/>. Read-only.</summary>
    /// <exception cref="Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    Task<Project> GetRequiredAsync(string projectKey, CancellationToken ct = default);

    Task<bool> ExistsAsync(string projectKey, CancellationToken ct = default);

    /// <summary>The Project's Environments, ordered by creation time.</summary>
    Task<IReadOnlyList<Environment>> GetEnvironmentsAsync(
        Guid projectId,
        CancellationToken ct = default
    );

    /// <summary>The <paramref name="project"/>'s Environment with <paramref name="environmentKey"/>. Read-only.</summary>
    /// <exception cref="Exceptions.EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    Task<Environment> GetRequiredEnvironmentAsync(
        Project project,
        string environmentKey,
        CancellationToken ct = default
    );

    Task<bool> EnvironmentExistsAsync(
        Guid projectId,
        string environmentKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction that holds the Project's lock, and commits when it
    /// returns. Operations that keep "one config per Flag and Environment" true (Flag create, Environment
    /// create, archive) take this lock, so they take turns within a Project. Do every read the work depends
    /// on inside <paramref name="work"/>, after the lock is held: only then does it see what the previous
    /// holder committed.
    /// </summary>
    Task<T> InProjectLockAsync<T>(
        Guid projectId,
        Func<Task<T>> work,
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
