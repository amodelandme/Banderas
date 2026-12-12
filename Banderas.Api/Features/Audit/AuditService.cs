using System.Text.Json;
using System.Text.Json.Nodes;
using Banderas.Api.Infrastructure.Persistence;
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
        using JsonDocument changes = JsonDocument.Parse(InReadingOrder(entry.Changes));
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

    /// <summary>
    /// The changes with <c>before</c> ahead of <c>after</c> in each field. <c>jsonb</c> stores an object's
    /// members sorted by length, not as written, which would put <c>after</c> first.
    /// </summary>
    private static string InReadingOrder(string changes)
    {
        JsonObject fields = JsonNode.Parse(changes)!.AsObject();
        JsonObject ordered = [];
        foreach ((string field, JsonNode? change) in fields)
        {
            ordered[field] = new JsonObject
            {
                ["before"] = change?["before"]?.DeepClone(),
                ["after"] = change?["after"]?.DeepClone(),
            };
        }

        return ordered.ToJsonString();
    }
}
