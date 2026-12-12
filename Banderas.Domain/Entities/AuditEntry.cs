using System.Text.Json;

namespace Banderas.Domain.Entities;

/// <summary>
/// One management action in the audit log (#122, #125): who did what, where, and which fields changed.
/// Append-only: nothing changes an entry once built, and the database refuses updates and deletes.
/// </summary>
/// <remarks>
/// The Project, Environment and target are stored as keys, not foreign keys: keys never change and are never
/// reused, and the history must outlive the rows it describes.
/// </remarks>
public sealed class AuditEntry
{
    /// <summary>Database identity: both the order of the log and the paging cursor.</summary>
    public long Id { get; private set; }

    /// <summary>UTC time the entry was built, just before the change was saved.</summary>
    public DateTime OccurredAt { get; private set; }

    /// <summary>The actor's stable user ID (<c>system</c> for seeding).</summary>
    public string ActorId { get; private set; }

    /// <summary>The actor's display name at the time.</summary>
    public string ActorName { get; private set; }

    /// <summary>One of <see cref="AuditActions.All"/>.</summary>
    public string Action { get; private set; }

    /// <summary>The Project the action happened in.</summary>
    public string? ProjectKey { get; private set; }

    /// <summary>The Environment, for actions on one Environment.</summary>
    public string? EnvironmentKey { get; private set; }

    /// <summary>What was acted on, within its scope: a Project, Environment or Flag key.</summary>
    public string? Target { get; private set; }

    /// <summary>
    /// The changed fields as a JSON object: <c>{"field": {"before": …, "after": …}}</c>. Empty (<c>{}</c>) for
    /// an action that changed nothing.
    /// </summary>
    public string Changes { get; private set; }

    /// <param name="actorId">The actor's user ID, already cleaned by the caller.</param>
    /// <param name="actorName">The actor's display name, already cleaned by the caller.</param>
    /// <param name="action">One of <see cref="AuditActions.All"/>.</param>
    /// <param name="projectKey">The Project key, if any.</param>
    /// <param name="environmentKey">The Environment key, if any.</param>
    /// <param name="target">The key of what was acted on, if any.</param>
    /// <param name="changes">A JSON object of before/after values.</param>
    /// <exception cref="ArgumentException">
    /// The action isn't a fixed one, the actor is empty, or the changes aren't a JSON object. Each is a
    /// programming error, never user input.
    /// </exception>
    public AuditEntry(
        string actorId,
        string actorName,
        string action,
        string? projectKey,
        string? environmentKey,
        string? target,
        string changes
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorName);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(changes);

        if (!AuditActions.All.Contains(action))
        {
            throw new ArgumentException($"'{action}' isn't an audited action.", nameof(action));
        }

        if (!IsJsonObject(changes))
        {
            throw new ArgumentException("Changes must be a JSON object.", nameof(changes));
        }

        OccurredAt = DateTime.UtcNow;
        ActorId = actorId;
        ActorName = actorName;
        Action = action;
        ProjectKey = projectKey;
        EnvironmentKey = environmentKey;
        Target = target;
        Changes = changes;
    }

    private AuditEntry() // EF Core target
    {
        ActorId = string.Empty;
        ActorName = string.Empty;
        Action = string.Empty;
        Changes = string.Empty;
    }

    private static bool IsJsonObject(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
