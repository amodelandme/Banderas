using System.Text.Json.Nodes;
using Banderas.Api.Shared;
using Banderas.Evaluation;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// Documents the rollout object. The DTOs carry it as a raw <c>JsonElement</c> (the engine parses it), which
/// would otherwise appear as an empty schema. This publishes a <c>Rollout</c> schema, one of four types
/// chosen by <c>type</c>, and points every <c>rollout</c> property at it. The field names are the engine's
/// contract (<c>Banderas.Evaluation.Rollout</c>); the limits are the writer's
/// (<see cref="EnvironmentConfigRules"/>), published here from the same constants.
/// </summary>
internal sealed class RolloutSchemaTransformer : IOpenApiDocumentTransformer
{
    private const string RolloutSchema = "Rollout";

    /// <summary>The schemas whose <c>rollout</c> property is the rollout object.</summary>
    private static readonly string[] SchemasWithRollout =
    [
        nameof(UpdateEnvironmentConfigRequest),
        nameof(EnvironmentConfigResponse),
    ];

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        IDictionary<string, IOpenApiSchema> schemas = document.Components.Schemas;

        schemas["RolloutSplitEntry"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "One entry of a weighted Split.",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["variation"] = VariationKey("Served to the entry's share of users."),
                ["weight"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Number,
                    Minimum = "0",
                    Maximum = "100",
                    MultipleOf = 0.01m,
                    Description =
                        "The entry's share in percent: from 0 to 100, with at most two decimal places. "
                        + "0 keeps the Variation in the Split while serving it to nobody.",
                },
            },
            Required = new HashSet<string> { "variation", "weight" },
            AdditionalPropertiesAllowed = false,
        };
        schemas["RolloutServe"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description =
                "What a Rule or the Fallthrough serves: exactly one of `variation` (one Variation) or "
                + "`split` (a weighted Split across several).",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["variation"] = VariationKey("The Variation served."),
                ["split"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MinItems = 2,
                    Items = new OpenApiSchemaReference("RolloutSplitEntry", document),
                    Description =
                        "At least 2 entries, no Variation twice, weights adding up to exactly 100. A user "
                        + "gets the first entry whose running total of weights × 100 is above their Bucket "
                        + "(0–9,999), so reordering the entries moves users. Every Split on a Flag uses the "
                        + "same Bucket for a user. Reason Split; needs a user ID at evaluation.",
                },
            },
            OneOf =
            [
                new OpenApiSchema { Required = new HashSet<string> { "variation" } },
                new OpenApiSchema { Required = new HashSet<string> { "split" } },
            ],
            AdditionalPropertiesAllowed = false,
        };
        schemas["RolloutCondition"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description =
                "One test of a user's Attribute. A missing Attribute (no user ID, no roles, or a name the "
                + "evaluate request's `attributes` don't hold), or one whose type differs from the values', "
                + "makes the Condition false, `notIn` included. There is no type coercion.",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["attribute"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    MinLength = 1,
                    MaxLength = AttributeNameRules.MaxLength,
                    Description =
                        "`userId` (the user ID, compared exactly and case-sensitively), `roles` (any of the "
                        + "user's roles, ASCII case-insensitively: `A–Z` equals `a–z`, nothing else folds), "
                        + "or the name of one of the evaluate request's `attributes` (case-sensitive). "
                        + $"A name is {AttributeNameRules.Description}.",
                },
                ["operator"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Enum = [.. Condition.Operators.Select(op => (JsonNode)JsonValue.Create(op))],
                    Description =
                        "`in` / `notIn`: equals any / none of the values (strings, numbers or booleans, "
                        + "all of one type). `startsWith`, `endsWith`, `contains`: any of the strings "
                        + "matches, ordinal and case-sensitive. `greaterThan`, `greaterThanOrEqual`, "
                        + "`lessThan`, `lessThanOrEqual`: compares with exactly one number, as exact "
                        + "decimals (`0.3` equals `0.30`). `roles` allows only `in` and `notIn`.",
                },
                ["values"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MinItems = 1,
                    MaxItems = EnvironmentConfigRules.MaxValuesPerCondition,
                    Items = new OpenApiSchema
                    {
                        Type =
                            JsonSchemaType.String | JsonSchemaType.Number | JsonSchemaType.Boolean,
                        MinLength = 1,
                        MaxLength = EnvironmentConfigRules.MaxConditionValueLength,
                    },
                    Description =
                        $"1–{EnvironmentConfigRules.MaxValuesPerCondition} values of the type the "
                        + "operator compares. Strings are non-empty and at most "
                        + $"{EnvironmentConfigRules.MaxConditionValueLength} characters.",
                },
            },
            Required = new HashSet<string> { "attribute", "operator", "values" },
            AdditionalPropertiesAllowed = false,
        };
        schemas["RolloutRule"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "Serves its Variation or Split when every Condition holds (AND).",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["conditions"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MinItems = 1,
                    MaxItems = EnvironmentConfigRules.MaxConditionsPerRule,
                    Items = new OpenApiSchemaReference("RolloutCondition", document),
                    Description =
                        $"1–{EnvironmentConfigRules.MaxConditionsPerRule} Conditions, all of which must hold.",
                },
                ["serve"] = new OpenApiSchemaReference("RolloutServe", document),
            },
            Required = new HashSet<string> { "conditions", "serve" },
            AdditionalPropertiesAllowed = false,
        };
        schemas["RulesRollout"] = RolloutType(
            "rules",
            "Tests `rules` top to bottom: the first Rule whose Conditions all hold decides, with its 0-based "
                + "`ruleIndex`. When none does, `fallthrough` decides, with `ruleIndex` null. One Variation "
                + "gives Reason TargetingMatch from a Rule and Default from the Fallthrough; a Split gives "
                + "Reason Split from either. "
                + $"At most {EnvironmentConfigRules.MaxRolloutBytes} bytes of JSON. "
                + "A field the format doesn't define, anywhere, is rejected.",
            new Dictionary<string, IOpenApiSchema>
            {
                ["rules"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MaxItems = EnvironmentConfigRules.MaxRules,
                    Items = new OpenApiSchemaReference("RolloutRule", document),
                    Description =
                        $"0–{EnvironmentConfigRules.MaxRules} Rules, in order. The first one met decides.",
                },
                ["fallthrough"] = new OpenApiSchemaReference("RolloutServe", document),
            }
        );
        schemas["EveryoneRollout"] = RolloutType(
            "everyone",
            "Serves one Variation to everyone. Reason Default.",
            new Dictionary<string, IOpenApiSchema>
            {
                ["variation"] = VariationKey("The Variation served."),
            }
        );
        schemas["PercentageRollout"] = RolloutType(
            "percentage",
            "Serves `variation` to users whose Bucket is below `percentage × 100`, and `otherwise` to "
                + "everyone else. Reason Split. Needs a user ID at evaluation.",
            new Dictionary<string, IOpenApiSchema>
            {
                ["percentage"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Number,
                    Minimum = "0",
                    Maximum = "100",
                    MultipleOf = 0.01m,
                    Description = "From 0 to 100, with at most two decimal places.",
                },
                ["variation"] = VariationKey("Served to users the rollout includes."),
                ["otherwise"] = VariationKey("Served to everyone else."),
            }
        );
        schemas["RolesRollout"] = RolloutType(
            "roles",
            "Serves `variation` to users with any listed role (ASCII case-insensitive: `A–Z` equals "
                + "`a–z`, nothing else folds), with Reason "
                + "Targeting Match, and `otherwise` to everyone else, with Reason Default.",
            new Dictionary<string, IOpenApiSchema>
            {
                ["roles"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MinItems = 1,
                    Items = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                    Description = "The roles that match. At least one; none empty.",
                },
                ["variation"] = VariationKey("Served to users with a listed role."),
                ["otherwise"] = VariationKey("Served to everyone else."),
            }
        );
        schemas[RolloutSchema] = new OpenApiSchema
        {
            Description =
                "How a Flag that is on picks a Variation in one Environment. Every Variation key it "
                + "names must be in the Flag's menu. Validated, never sanitized.",
            OneOf =
            [
                new OpenApiSchemaReference("RulesRollout", document),
                new OpenApiSchemaReference("EveryoneRollout", document),
                new OpenApiSchemaReference("PercentageRollout", document),
                new OpenApiSchemaReference("RolesRollout", document),
            ],
            Discriminator = new OpenApiDiscriminator
            {
                PropertyName = "type",
                Mapping = new Dictionary<string, OpenApiSchemaReference>
                {
                    ["rules"] = new("RulesRollout", document),
                    ["everyone"] = new("EveryoneRollout", document),
                    ["percentage"] = new("PercentageRollout", document),
                    ["roles"] = new("RolesRollout", document),
                },
            },
        };

        foreach (string name in SchemasWithRollout)
        {
            if (
                schemas.TryGetValue(name, out IOpenApiSchema? schema)
                && schema is OpenApiSchema owner
                && owner.Properties is not null
                && owner.Properties.TryGetValue("rollout", out IOpenApiSchema? rollout)
            )
            {
                owner.Properties["rollout"] = new OpenApiSchemaReference(RolloutSchema, document)
                {
                    Description = rollout.Description,
                };
            }
        }

        return Task.CompletedTask;
    }

    private static OpenApiSchema RolloutType(
        string type,
        string description,
        Dictionary<string, IOpenApiSchema> fields
    )
    {
        Dictionary<string, IOpenApiSchema> properties = new()
        {
            ["type"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = [JsonValue.Create(type)],
            },
        };
        foreach ((string name, IOpenApiSchema field) in fields)
        {
            properties[name] = field;
        }

        return new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = description,
            Properties = properties,
            Required = new HashSet<string>(properties.Keys),
            AdditionalPropertiesAllowed = false,
        };
    }

    private static OpenApiSchema VariationKey(string description) =>
        new()
        {
            Type = JsonSchemaType.String,
            Description = $"{description} A Variation key in the Flag's menu.",
        };
}
