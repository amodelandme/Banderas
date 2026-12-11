using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// Persistence for flag definitions and their environment configs. Lookups are by Project and Flag Key.
/// Reads skip archived Flags. The single-Flag loads for changes (<see cref="GetByKeyForUpdateAsync"/>,
/// <see cref="GetRequiredForUpdateAsync"/>) and <see cref="KeyExistsAsync"/> don't: a change to an archived
/// Flag is refused by the Flag itself (<see cref="FlagDefinition.Archive"/> and its other mutations), not here.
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

    /// <summary>
    /// The Flag with <paramref name="flagKey"/>, archived or not, and its configs, tracked for changes, or
    /// <see langword="null"/>.
    /// </summary>
    public async Task<FlagDefinition?> GetByKeyForUpdateAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) => await InProject(projectId).FirstOrDefaultAsync(f => f.Key == flagKey, ct);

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
    /// The Flag with <paramref name="flagKey"/>, archived or not, and its configs, tracked for changes. An
    /// archived Flag is returned so that its own mutation refuses the change (409, not 404).
    /// </summary>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    public async Task<FlagDefinition> GetRequiredForUpdateAsync(
        Project project,
        string flagKey,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(project);

        return await GetByKeyForUpdateAsync(project.Id, flagKey, ct)
            ?? throw new FlagNotFoundException(project.Key, flagKey);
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

    /// <summary>The Project's Flags, archived or not, with their configs.</summary>
    private IQueryable<FlagDefinition> InProject(Guid projectId) =>
        _context.FlagDefinitions.Include(f => f.Configs).Where(f => f.ProjectId == projectId);

    /// <summary>The Project's non-archived Flags with their configs.</summary>
    private IQueryable<FlagDefinition> Active(Guid projectId) =>
        InProject(projectId).Where(f => !f.IsArchived);
}
