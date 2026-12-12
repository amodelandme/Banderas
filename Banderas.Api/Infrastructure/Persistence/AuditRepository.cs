using Banderas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// The audit log (#125): add and read, nothing else. It shares the request's <see cref="BanderasDbContext"/>,
/// so an entry added here is saved by the same <c>SaveChangesAsync</c> (and transaction) as the change it
/// describes, through whichever repository saves that change.
/// </summary>
public sealed class AuditRepository
{
    private readonly BanderasDbContext _context;

    public AuditRepository(BanderasDbContext context)
    {
        _context = context;
    }

    /// <summary>Adds an entry, saved with the next <c>SaveChangesAsync</c> of this unit of work.</summary>
    public void Add(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _context.AuditEntries.Add(entry);
    }

    /// <summary>
    /// Up to <paramref name="take"/> entries matching every filter given, newest (highest <c>Id</c>) first.
    /// Read-only.
    /// </summary>
    public async Task<IReadOnlyList<AuditEntry>> FindAsync(
        AuditFilter filter,
        int take,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(filter);

        IQueryable<AuditEntry> query = _context.AuditEntries.AsNoTracking();
        if (filter.Before is { } before)
        {
            query = query.Where(e => e.Id < before);
        }

        if (filter.ProjectKey is { } project)
        {
            query = query.Where(e => e.ProjectKey == project);
        }

        if (filter.EnvironmentKey is { } environment)
        {
            query = query.Where(e => e.EnvironmentKey == environment);
        }

        if (filter.Target is { } target)
        {
            query = query.Where(e => e.Target == target);
        }

        if (filter.ActorId is { } actor)
        {
            query = query.Where(e => e.ActorId == actor);
        }

        if (filter.From is { } from)
        {
            query = query.Where(e => e.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(e => e.OccurredAt <= to);
        }

        return await query.OrderByDescending(e => e.Id).Take(take).ToListAsync(ct);
    }
}

/// <summary>
/// Exact-match filters on the audit log; <see langword="null"/> means any. <see cref="From"/> and
/// <see cref="To"/> are inclusive UTC bounds; <see cref="Before"/> keeps entries with a lower <c>Id</c>.
/// </summary>
public sealed record AuditFilter(
    string? ProjectKey = null,
    string? EnvironmentKey = null,
    string? Target = null,
    string? ActorId = null,
    DateTime? From = null,
    DateTime? To = null,
    long? Before = null
);
