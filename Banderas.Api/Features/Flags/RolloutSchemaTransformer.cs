using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// Documents the rollout object. The DTOs carry it as a raw <c>JsonElement</c> (the engine parses it), which
/// would otherwise appear as an empty schema. This publishes a <c>Rollout</c> schema, one of three types
/// chosen by <c>type</c>, and points every <c>rollout</c> property at it. The field names are the engine's
/// contract (<c>Banderas.Evaluation.Rollout</c>).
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
                new OpenApiSchemaReference("EveryoneRollout", document),
                new OpenApiSchemaReference("PercentageRollout", document),
                new OpenApiSchemaReference("RolesRollout", document),
            ],
            Discriminator = new OpenApiDiscriminator
            {
                PropertyName = "type",
                Mapping = new Dictionary<string, OpenApiSchemaReference>
                {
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
