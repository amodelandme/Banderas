using Banderas.Domain.Entities;
using Banderas.Domain.Enums;

namespace Banderas.Domain.Interfaces;

public interface IBanderasRepository
{
    Task<Flag?> GetByNameReadOnlyAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    );

    Task<Flag?> GetByNameForUpdateAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    );

    /// <summary>
    /// Returns true if a non-archived flag with the given name and environment
    /// already exists in the store.
    /// </summary>
    Task<bool> ExistsAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    );

    Task<IReadOnlyList<Flag>> GetAllAsync(
        EnvironmentType? environment = null,
        CancellationToken ct = default
    );
    Task AddAsync(Flag flag, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
