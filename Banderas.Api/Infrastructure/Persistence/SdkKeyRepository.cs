using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// Persistence for SDK Keys (#126): the Admin's create, list and revoke, and the SdkKey scheme's lookup by
/// hash on every evaluate request, with no cache, so a revoked key is refused from the next request on.
/// </summary>
public sealed class SdkKeyRepository
{
    private readonly BanderasDbContext _context;

    public SdkKeyRepository(BanderasDbContext context)
    {
        _context = context;
    }

    /// <summary>The Environment's keys, revoked ones included, oldest first. Read-only.</summary>
    public async Task<IReadOnlyList<SdkKey>> GetForEnvironmentAsync(
        Guid environmentId,
        CancellationToken ct = default
    ) =>
        await _context
            .SdkKeys.AsNoTracking()
            .Where(k => k.EnvironmentId == environmentId)
            .OrderBy(k => k.CreatedAt)
            .ThenBy(k => k.Id)
            .ToListAsync(ct);

    /// <summary>How many of the Environment's keys of <paramref name="kind"/> are not revoked.</summary>
    public async Task<int> CountActiveAsync(
        Guid environmentId,
        SdkKeyKind kind,
        CancellationToken ct = default
    ) =>
        await _context.SdkKeys.CountAsync(
            k => k.EnvironmentId == environmentId && k.Kind == kind && k.RevokedAt == null,
            ct
        );

    /// <summary>The <paramref name="environment"/>'s key with <paramref name="id"/>, tracked, revoked or not.</summary>
    /// <exception cref="SdkKeyNotFoundException">The Environment has no key with this ID.</exception>
    public async Task<SdkKey> GetRequiredForUpdateAsync(
        Project project,
        Environment environment,
        Guid id,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(environment);

        return await _context.SdkKeys.FirstOrDefaultAsync(
                k => k.EnvironmentId == environment.Id && k.Id == id,
                ct
            ) ?? throw new SdkKeyNotFoundException(project.Key, environment.Key, id);
    }

    /// <summary>
    /// The active key whose SHA-256 is <paramref name="hash"/>, with the keys of its Project and Environment, or
    /// <see langword="null"/> for an unknown or revoked key. Read-only.
    /// </summary>
    public async Task<SdkKeyCredential?> FindActiveByHashAsync(
        byte[] hash,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(hash);

        return await (
            from key in _context.SdkKeys.AsNoTracking()
            join environment in _context.Environments on key.EnvironmentId equals environment.Id
            join project in _context.Projects on environment.ProjectId equals project.Id
            where key.Hash == hash && key.RevokedAt == null
            select new SdkKeyCredential(key.Id, key.Kind, project.Key, environment.Key)
        ).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Sets the key's last-used time to <paramref name="now"/>, unless it was set within
    /// <paramref name="interval"/> before it: a conditional update, so instances that each let a request through
    /// still write at most once per interval between them. Returns whether a row changed.
    /// </summary>
    public async Task<bool> TryRecordUseAsync(
        Guid id,
        DateTime now,
        TimeSpan interval,
        CancellationToken ct = default
    )
    {
        DateTime cutoff = now - interval;
        int rows = await _context
            .SdkKeys.Where(k => k.Id == id && (k.LastUsedAt == null || k.LastUsedAt <= cutoff))
            .ExecuteUpdateAsync(set => set.SetProperty(k => k.LastUsedAt, now), ct);
        return rows > 0;
    }

    public async Task AddAsync(SdkKey key, CancellationToken ct = default) =>
        await _context.SdkKeys.AddAsync(key, ct);

    /// <summary>Saves pending changes, the audit entry added through <see cref="AuditRepository"/> included.</summary>
    public async Task SaveChangesAsync(CancellationToken ct = default) =>
        await _context.SaveChangesAsync(ct);
}

/// <summary>An active SDK Key as the SdkKey scheme needs it: who it is, and the one Environment it opens.</summary>
public sealed record SdkKeyCredential(
    Guid Id,
    SdkKeyKind Kind,
    string ProjectKey,
    string EnvironmentKey
);
