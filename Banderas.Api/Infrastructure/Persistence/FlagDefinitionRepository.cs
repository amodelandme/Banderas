using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// Persistence for flag definitions and their environment configs. Lookups are by Project and Flag Key.
/// Every read except <see cref="KeyExistsAsync"/> skips archived Flags (<see cref="GetRequiredForUpdateAsync"/>
/// checks the Key only to tell an archived Flag from a missing one).
/// </summary>
public sealed class FlagDefinitionRepository
{
    private readonly BanderasDbContext _context;

    public FlagDefinitionRepository(BanderasDbContext context)
    {
        _context = context;
    }

    /// <summary>The Project's non-archived Flags with their configs, ordered by Key. Read-only.</summary>
    public async Task<IReadOnlyList<FlagDefinition>> GetAllAsync(
        Guid projectId,
        CancellationToken ct = default
    ) => await Active(projectId).AsNoTracking().OrderBy(f => f.Key).ToListAsync(ct);

    /// <summary>The Project's non-archived Flags with their configs, tracked for changes.</summary>
    public async Task<IReadOnlyList<FlagDefinition>> GetAllForUpdateAsync(
        Guid projectId,
        CancellationToken ct = default
    ) => await Active(projectId).ToListAsync(ct);

    /// <summary>The non-archived Flag with <paramref name="flagKey"/> and its configs, or <see langword="null"/>. Read-only.</summary>
    public async Task<FlagDefinition?> GetByKeyAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) => await Active(projectId).AsNoTracking().FirstOrDefaultAsync(f => f.Key == flagKey, ct);

    /// <summary>The non-archived Flag with <paramref name="flagKey"/>, tracked for changes, or <see langword="null"/>.</summary>
    public async Task<FlagDefinition?> GetByKeyForUpdateAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) => await Active(projectId).FirstOrDefaultAsync(f => f.Key == flagKey, ct);

    /// <summary>The non-archived Flag with <paramref name="flagKey"/> and its configs. Read-only.</summary>
    /// <exception cref="FlagNotFoundException">No non-archived Flag has this Key.</exception>
    public async Task<FlagDefinition> GetRequiredAsync(
        Project project,
        string flagKey,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(project);

        return await GetByKeyAsync(project.Id, flagKey, ct)
            ?? throw new FlagNotFoundException(project.Key, flagKey);
    }

    /// <summary>
    /// The Flag with <paramref name="flagKey"/> and its configs, tracked for changes. For changes to a Flag:
    /// a change to a retired Flag is a conflict, not a miss.
    /// </summary>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    public async Task<FlagDefinition> GetRequiredForUpdateAsync(
        Project project,
        string flagKey,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(project);

        // Archived Flags are left out of every read, so only the Key check can tell them apart from a
        // missing one.
        return await GetByKeyForUpdateAsync(project.Id, flagKey, ct)
            ?? throw (
                await KeyExistsAsync(project.Id, flagKey, ct)
                    ? (BanderasException)
                        new FlagDomainException(
                            $"Flag '{flagKey}' is archived and cannot be modified."
                        )
                    : new FlagNotFoundException(project.Key, flagKey)
            );
    }

    /// <summary>Whether any Flag in the Project, archived or not, has <paramref name="flagKey"/>.</summary>
    public async Task<bool> KeyExistsAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) =>
        await _context.FlagDefinitions.AnyAsync(
            f => f.ProjectId == projectId && f.Key == flagKey,
            ct
        );

    /// <summary>Adds a new Flag with its configs.</summary>
    public async Task AddAsync(FlagDefinition flag, CancellationToken ct = default) =>
        await _context.FlagDefinitions.AddAsync(flag, ct);

    /// <summary>
    /// Saves pending changes. A Key race that slips past <see cref="KeyExistsAsync"/> surfaces as
    /// <see cref="DuplicateFlagKeyException"/>, and a concurrent edit as
    /// <see cref="FlagConcurrencyException"/>.
    /// </summary>
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        // Captured before saving: a concurrent request can race past KeyExistsAsync, and then the
        // unique index (Postgres 23505) names the Key that was taken.
        List<FlagDefinition> added =
        [
            .. _context
                .ChangeTracker.Entries<FlagDefinition>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity),
        ];

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            string? flagKey = ex
                .Entries.Select(e => e.Entity)
                .OfType<FlagDefinition>()
                .Select(f => f.Key)
                .FirstOrDefault();
            throw flagKey is null
                ? new FlagConcurrencyException()
                : new FlagConcurrencyException(flagKey);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: FlagDefinitionConfiguration.KeyIndexName,
                    }
                && added.Count == 1
            )
        {
            FlagDefinition flag = added[0];
            string projectKey = await _context
                .Projects.Where(p => p.Id == flag.ProjectId)
                .Select(p => p.Key)
                .SingleAsync(CancellationToken.None);
            throw new DuplicateFlagKeyException(projectKey, flag.Key);
        }
    }

    private IQueryable<FlagDefinition> Active(Guid projectId) =>
        _context
            .FlagDefinitions.Include(f => f.Configs)
            .Where(f => f.ProjectId == projectId && !f.IsArchived);
}
