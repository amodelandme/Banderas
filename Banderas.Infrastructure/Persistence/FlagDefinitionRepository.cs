using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Banderas.Infrastructure.Persistence;

public sealed class FlagDefinitionRepository : IFlagDefinitionRepository
{
    private readonly BanderasDbContext _context;

    public FlagDefinitionRepository(BanderasDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<FlagDefinition>> GetAllAsync(
        Guid projectId,
        CancellationToken ct = default
    ) => await Active(projectId).AsNoTracking().OrderBy(f => f.Key).ToListAsync(ct);

    public async Task<IReadOnlyList<FlagDefinition>> GetAllForUpdateAsync(
        Guid projectId,
        CancellationToken ct = default
    ) => await Active(projectId).ToListAsync(ct);

    public async Task<FlagDefinition?> GetByKeyAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) => await Active(projectId).AsNoTracking().FirstOrDefaultAsync(f => f.Key == flagKey, ct);

    public async Task<FlagDefinition?> GetByKeyForUpdateAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) => await Active(projectId).FirstOrDefaultAsync(f => f.Key == flagKey, ct);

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

    public async Task<bool> KeyExistsAsync(
        Guid projectId,
        string flagKey,
        CancellationToken ct = default
    ) =>
        await _context.FlagDefinitions.AnyAsync(
            f => f.ProjectId == projectId && f.Key == flagKey,
            ct
        );

    public async Task AddAsync(FlagDefinition flag, CancellationToken ct = default) =>
        await _context.FlagDefinitions.AddAsync(flag, ct);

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
