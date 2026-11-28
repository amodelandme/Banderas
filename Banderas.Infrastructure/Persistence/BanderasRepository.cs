using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Banderas.Infrastructure.Persistence;

public sealed class BanderasRepository : IBanderasRepository
{
    private readonly BanderasDbContext _context;

    public BanderasRepository(BanderasDbContext context)
    {
        _context = context;
    }

    public async Task<Flag?> GetByNameReadOnlyAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    )
    {
        return await _context
            .Flags.Where(f => f.Name == name && f.Environment == environment && !f.IsArchived)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Flag?> GetByNameForUpdateAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    )
    {
        return await _context
            .Flags.Where(f => f.Name == name && f.Environment == environment && !f.IsArchived)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Flag>> GetAllAsync(
        EnvironmentType? environment = null,
        CancellationToken ct = default
    )
    {
        IQueryable<Flag> query = _context.Flags.Where(f => !f.IsArchived);

        if (environment.HasValue)
        {
            query = query.Where(f => f.Environment == environment.Value);
        }

        return await query.OrderBy(f => f.Name).ToListAsync(ct);
    }

    public async Task<bool> ExistsAsync(
        string name,
        EnvironmentType environment,
        CancellationToken ct = default
    ) =>
        await _context
            .Flags.Where(f => f.Name == name && f.Environment == environment && !f.IsArchived)
            .AnyAsync(ct);

    public async Task AddAsync(Flag flag, CancellationToken ct = default)
    {
        await _context.Flags.AddAsync(flag, ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        // Capture any pending Added flags before saving so we have context
        // if a concurrent request races past the ExistsAsync check and the DB
        // unique constraint fires (Postgres error 23505).
        var pendingAdds = _context
            .ChangeTracker.Entries<Flag>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Flag? conflicted = ex.Entries.Select(e => e.Entity).OfType<Flag>().FirstOrDefault();
            if (conflicted is not null)
            {
                throw new FlagConcurrencyException(conflicted.Name, conflicted.Environment);
            }
            throw new FlagConcurrencyException();
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: "23505" }
                && pendingAdds.Count == 1
            )
        {
            throw new DuplicateFlagNameException(pendingAdds[0].Name, pendingAdds[0].Environment);
        }
    }
}
