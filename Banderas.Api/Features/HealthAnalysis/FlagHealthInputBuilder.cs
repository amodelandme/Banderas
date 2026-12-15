using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>
/// Builds the AI health analysis input for a Project's Flags. Pure: no database access, so it is tested
/// without fakes.
/// </summary>
public static class FlagHealthInputBuilder
{
    /// <summary>Keeps sanitized JSON readable in the prompt: it is never embedded in HTML.</summary>
    private static readonly JsonSerializerOptions RelaxedJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// One input per Flag, in the order given (the repository has already left out archived Flags), each with its config in every Environment, in
    /// the order of <paramref name="environments"/>.
    /// </summary>
    /// <remarks>
    /// Every operator-written string goes through <paramref name="sanitizer"/>: Key, Name, description, tags,
    /// Variation keys and values, Environment keys and Off Variations. The Variation kind is enum-derived, not
    /// operator input. Variation values are JSON, so they are sanitized string by string (see
    /// <see cref="SanitizeJson"/>). A rollout is never sent: only its <see cref="RolloutSummary"/>, which leaves
    /// out every Condition value and sanitizes the Attribute names and Variation keys it keeps.
    /// </remarks>
    public static IReadOnlyList<FlagHealthInput> Build(
        IReadOnlyList<Environment> environments,
        IReadOnlyList<FlagDefinition> flags,
        IPromptSanitizer sanitizer
    )
    {
        ArgumentNullException.ThrowIfNull(environments);
        ArgumentNullException.ThrowIfNull(flags);
        ArgumentNullException.ThrowIfNull(sanitizer);

        return [.. flags.Select(flag => ToSanitizedInput(flag, environments, sanitizer))];
    }

    private static FlagHealthInput ToSanitizedInput(
        FlagDefinition flag,
        IReadOnlyList<Environment> environments,
        IPromptSanitizer sanitizer
    ) =>
        new(
            sanitizer.Sanitize(flag.Key),
            sanitizer.Sanitize(flag.Name),
            flag.Description is null ? null : sanitizer.Sanitize(flag.Description),
            [.. flag.Tags.Select(sanitizer.Sanitize)],
            [
                .. flag.Variations.Select(v => new VariationResponse(
                    sanitizer.Sanitize(v.Key),
                    v.Kind.ToString(),
                    SanitizeJson(v.Value, sanitizer)
                )),
            ],
            flag.CreatedAt,
            flag.UpdatedAt,
            [.. environments.Select(environment => ToSanitizedConfig(flag, environment, sanitizer))]
        );

    /// <summary>A missing config is a broken invariant (<see cref="FlagDefinition.GetConfig"/>), never left out.</summary>
    private static EnvironmentConfigHealthInput ToSanitizedConfig(
        FlagDefinition flag,
        Environment environment,
        IPromptSanitizer sanitizer
    )
    {
        EnvironmentConfig config = flag.GetConfig(environment);
        return new(
            sanitizer.Sanitize(environment.Key),
            config.IsOn,
            sanitizer.Sanitize(config.OffVariation),
            RolloutSummary.From(
                config.Rollout,
                flag.Variations.Select(variation => variation.Key),
                sanitizer
            )
        );
    }

    /// <summary>
    /// Sanitizes a JSON document string by string: every string value and property name goes through the
    /// prompt sanitizer, and numbers, booleans and null stay as they are, since they can't carry text. The
    /// result is still the same JSON shape, and each string is capped on its own instead of the whole document
    /// being cut at the sanitizer's length limit. Text that isn't JSON is sanitized whole.
    /// </summary>
    private static string SanitizeJson(string json, IPromptSanitizer sanitizer)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return sanitizer.Sanitize(json);
        }

        return SanitizeNode(node, sanitizer)?.ToJsonString(RelaxedJson) ?? "null";
    }

    private static JsonNode? SanitizeNode(JsonNode? node, IPromptSanitizer sanitizer)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                JsonObject sanitizedObject = [];
                foreach (KeyValuePair<string, JsonNode?> property in jsonObject)
                {
                    // An indexer, not Add: two names that sanitize alike keep the last value, not throw.
                    sanitizedObject[sanitizer.Sanitize(property.Key)] = SanitizeNode(
                        property.Value,
                        sanitizer
                    );
                }

                return sanitizedObject;
            case JsonArray jsonArray:
                return new JsonArray([.. jsonArray.Select(n => SanitizeNode(n, sanitizer))]);
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                return JsonValue.Create(sanitizer.Sanitize(value.GetValue<string>()));
            default:
                return node?.DeepClone();
        }
    }
}
