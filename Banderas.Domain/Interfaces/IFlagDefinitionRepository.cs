using Banderas.Domain.Entities;

namespace Banderas.Domain.Interfaces;

/// <summary>
/// Persistence for flag definitions and their environment configs. Lookups are by Project and Flag Key.
/// Every read except <see cref="KeyExistsAsync"/> skips archived Flags (<see cref="GetRequiredForUpdateAsync"/>
/// checks the Key only to tell an archived Flag from a missing one).
/// </summary>
public interface IFlagDefinitionRepository
{
    /// <summary>The Project's non-archived Flags with their configs, ordered by Key. Read-only.</summary>
    Task<IReadOnlyList<FlagDefinition>> GetAllAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>The Project's non-archived Flags with their configs, tracked for changes.</summary>
    Task<IReadOnlyList<FlagDefinition>> GetAllForUpdateAsync(
        Guid projectId,
        CancellationToken ct = default
    );

    /// <summary>The non-archived Flag with <paramref name="flagKey"/> and its configs, or <see langword="null"/>. Read-only.</summary>
    Task<FlagDefinition?> GetByKeyAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    );

    /// <summary>The non-archived Flag with <paramref name="flagKey"/>, tracked for changes, or <see langword="null"/>.</summary>
    Task<FlagDefinition?> GetByKeyForUpdateAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    );

    /// <summary>The non-archived Flag with <paramref name="flagKey"/> and its configs. Read-only.</summary>
    /// <exception cref="Exceptions.FlagNotFoundException">No non-archived Flag has this Key.</exception>
    Task<FlagDefinition> GetRequiredAsync(
        Project project,
        string flagKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// The Flag with <paramref name="flagKey"/> and its configs, tracked for changes. For changes to a Flag:
    /// a change to a retired Flag is a conflict, not a miss.
    /// </summary>
    /// <exception cref="Exceptions.FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="Exceptions.FlagDomainException">The Flag is archived.</exception>
    Task<FlagDefinition> GetRequiredForUpdateAsync(
        Project project,
        string flagKey,
        CancellationToken ct = default
    );

    /// <summary>Whether any Flag in the Project, archived or not, has <paramref name="flagKey"/>.</summary>
    Task<bool> KeyExistsAsync(Guid projectId, string flagKey, CancellationToken ct = default);

    /// <summary>Adds a new Flag with its configs.</summary>
    Task AddAsync(FlagDefinition flag, CancellationToken ct = default);

    /// <summary>
    /// Saves pending changes. A Key race that slips past <see cref="KeyExistsAsync"/> surfaces as
    /// <see cref="Exceptions.DuplicateFlagKeyException"/>, and a concurrent edit as
    /// <see cref="Exceptions.FlagConcurrencyException"/>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}
