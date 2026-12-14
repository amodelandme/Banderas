using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.Audit;

/// <summary>
/// Filters and paging for <c>GET /api/v1/audit</c>. Every filter is an exact match, and they combine. Pages
/// are newest first; pass a page's <c>nextBefore</c> as <see cref="Before"/> to read the next one.
/// </summary>
/// <remarks>
/// Bound from the query string, so <c>[JsonUnmappedMemberHandling]</c> doesn't apply: an unknown query
/// parameter is ignored, as on every GET.
/// </remarks>
public sealed record AuditQueryRequest
{
    /// <summary>The page size when <see cref="Limit"/> is absent.</summary>
    public const int DefaultLimit = 50;

    /// <summary>The largest page size accepted.</summary>
    public const int MaxLimit = 200;

    /// <summary>Only entries in this Project (key).</summary>
    [FromQuery(Name = "project")]
    public string? Project { get; init; }

    /// <summary>Only entries in this Environment (key).</summary>
    [FromQuery(Name = "environment")]
    public string? Environment { get; init; }

    /// <summary>Only entries about this target: a Project, Environment or Flag key.</summary>
    [FromQuery(Name = "target")]
    public string? Target { get; init; }

    /// <summary>Only entries by this actor (user ID; <c>system</c> for seeding).</summary>
    [FromQuery(Name = "actor")]
    public string? Actor { get; init; }

    /// <summary>Only entries at or after this time (ISO 8601 with an offset, e.g. <c>2026-12-01T00:00:00Z</c>).</summary>
    [FromQuery(Name = "from")]
    public DateTimeOffset? From { get; init; }

    /// <summary>Only entries at or before this time (ISO 8601 with an offset).</summary>
    [FromQuery(Name = "to")]
    public DateTimeOffset? To { get; init; }

    /// <summary>The cursor: only entries older than the entry with this <c>id</c>. From the previous page's <c>nextBefore</c>.</summary>
    [FromQuery(Name = "before")]
    public long? Before { get; init; }

    /// <summary>The page size: 1–200, default 50.</summary>
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }
}

/// <summary>One page of the audit log, newest first.</summary>
/// <param name="Entries">The entries on this page, newest first.</param>
/// <param name="NextBefore">
/// The <c>before</c> value for the next (older) page, or <see langword="null"/> when this is the last page.
/// </param>
public sealed record AuditPageResponse(IReadOnlyList<AuditEntryResponse> Entries, long? NextBefore);

/// <summary>One management action in the audit log.</summary>
/// <param name="Id">The entry's ID: increases with each entry, and is the paging cursor.</param>
/// <param name="OccurredAt">UTC time of the change.</param>
/// <param name="Actor">Who made the change.</param>
/// <param name="Action">
/// What was done: <c>project.created</c>, <c>environment.created</c>, <c>flag.created</c>, <c>flag.updated</c>,
/// <c>flag.archived</c>, <c>flag.config.updated</c>, <c>flag.config.migrated</c> (the system converted a
/// config's rollout to a newer format), <c>sdk_key.created</c> or <c>sdk_key.revoked</c>.
/// </param>
/// <param name="Project">The Project key.</param>
/// <param name="Environment">The Environment key, for actions in one Environment.</param>
/// <param name="Target">What was acted on, within its scope: a Project, Environment or Flag key.</param>
/// <param name="Changes">
/// The fields that changed: <c>{"field": {"before": …, "after": …}}</c>. A create has <c>before: null</c> on
/// every field; an update that changed nothing has <c>{}</c>. The fields come in no particular order.
/// </param>
public sealed record AuditEntryResponse(
    long Id,
    DateTime OccurredAt,
    AuditActorResponse Actor,
    string Action,
    string? Project,
    string? Environment,
    string? Target,
    JsonElement Changes
);

/// <summary>The person (or <c>system</c>) behind an audit entry.</summary>
/// <param name="Id">Their stable user ID.</param>
/// <param name="Name">Their display name at the time of the change.</param>
public sealed record AuditActorResponse(string Id, string Name);
