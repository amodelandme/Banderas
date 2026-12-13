using System.Text.Json;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;

namespace Banderas.Api.Features.Audit;

/// <summary>
/// Reads the audit log (#125). Entries are written by the services that make the changes, through
/// <see cref="AuditRepository"/>. Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class AuditService
{
    private readonly AuditRepository _audit;

    public AuditService(AuditRepository audit)
    {
        _audit = audit;
    }

    /// <summary>
    /// One page of entries matching the filters, newest first. Keyset paging on the entry ID: entries added
    /// while a client pages through never shift a page.
    /// </summary>
    /// <param name="query">Filters and paging; has passed its validator.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<AuditPageResponse> GetEntriesAsync(
        AuditQueryRequest query,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        int limit = query.Limit ?? AuditQueryRequest.DefaultLimit;
        AuditFilter filter = new(
            query.Project,
            query.Environment,
            query.Target,
            query.Actor,
            query.From?.UtcDateTime,
            query.To?.UtcDateTime,
            query.Before
        );

        // One extra row says whether an older page exists, without counting.
        IReadOnlyList<AuditEntry> found = await _audit.FindAsync(filter, limit + 1, ct);
        List<AuditEntryResponse> entries = [.. found.Take(limit).Select(ToResponse)];
        long? nextBefore = found.Count > limit ? entries[^1].Id : null;
        return new AuditPageResponse(entries, nextBefore);
    }

    private static AuditEntryResponse ToResponse(AuditEntry entry)
    {
        using JsonDocument changes = JsonDocument.Parse(AuditChanges.InReadingOrder(entry.Changes));
        return new(
            entry.Id,
            entry.OccurredAt,
            new AuditActorResponse(entry.ActorId, entry.ActorName),
            entry.Action,
            entry.ProjectKey,
            entry.EnvironmentKey,
            entry.Target,
            changes.RootElement.Clone()
        );
    }
}
