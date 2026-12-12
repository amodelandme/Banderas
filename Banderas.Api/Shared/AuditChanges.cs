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

    private static JsonObject Change(JsonNode? before, JsonNode? after) =>
        new() { ["before"] = before, ["after"] = after };

    private static JsonNode? ToNode(object? value) =>
        value switch
        {
            null => null,
            JsonNode node => node.DeepClone(),
            _ => JsonSerializer.SerializeToNode(value, value.GetType(), Options),
        };
}
