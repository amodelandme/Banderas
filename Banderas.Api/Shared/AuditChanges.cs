using System.Text.Json;
using System.Text.Json.Nodes;

namespace Banderas.Api.Shared;

/// <summary>
/// Builds an audit entry's <c>changes</c> object, <c>{"field": {"before": …, "after": …}}</c>, holding only
/// the fields that changed. Values are recorded as the API's camelCase JSON; a value that already is JSON (a
/// rollout) goes in as a <see cref="JsonNode"/>, so it is stored as an object, not an escaped string.
/// </summary>
internal sealed class AuditChanges
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly JsonObject _fields = [];

    /// <summary>Records a field of something new: always, with <c>before: null</c>.</summary>
    public AuditChanges Created(string field, object? after)
    {
        _fields[field] = Change(null, ToNode(after));
        return this;
    }

    /// <summary>
    /// Records a field of something that stops existing as what it was (a revoked SDK Key): always, with
    /// <c>after: null</c>. The mirror of <see cref="Created"/>.
    /// </summary>
    public AuditChanges Removed(string field, object? before)
    {
        _fields[field] = Change(ToNode(before), null);
        return this;
    }

    /// <summary>Records a field only when <paramref name="before"/> and <paramref name="after"/> differ as JSON.</summary>
    public AuditChanges Changed(string field, object? before, object? after)
    {
        JsonNode? beforeNode = ToNode(before);
        JsonNode? afterNode = ToNode(after);
        if (!JsonNode.DeepEquals(beforeNode, afterNode))
        {
            _fields[field] = Change(beforeNode, afterNode);
        }

        return this;
    }

    /// <summary>The changes as JSON text: <c>{}</c> when nothing changed.</summary>
    public string ToJson() => _fields.ToJsonString();

    /// <summary>
    /// Stored changes with <c>before</c> ahead of <c>after</c> in each field again. <c>jsonb</c> stores an
    /// object's members sorted by length, not as written, which puts <c>after</c> first.
    /// </summary>
    public static string InReadingOrder(string changes)
    {
        JsonObject ordered = [];
        foreach ((string field, JsonNode? change) in JsonNode.Parse(changes)!.AsObject())
        {
            ordered[field] = Change(change?[Before]?.DeepClone(), change?[After]?.DeepClone());
        }

        return ordered.ToJsonString();
    }

    private const string Before = "before";
    private const string After = "after";

    private static JsonObject Change(JsonNode? before, JsonNode? after) =>
        new() { [Before] = before, [After] = after };

    private static JsonNode? ToNode(object? value) =>
        value switch
        {
            null => null,
            JsonNode node => node.DeepClone(),
            _ => JsonSerializer.SerializeToNode(value, value.GetType(), Options),
        };
}
