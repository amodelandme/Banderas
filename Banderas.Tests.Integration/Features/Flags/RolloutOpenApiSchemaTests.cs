using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// The OpenAPI document publishes the rollout object as a <c>Rollout</c> schema, and the config DTOs point
/// their <c>rollout</c> property at it (the DTOs carry it as a raw <c>JsonElement</c>).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class RolloutOpenApiSchemaTests : IntegrationTestBase
{
    public RolloutOpenApiSchemaTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task OpenApiDocument_DescribesTheRolloutAsTheRulesTypeOnlyAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        // #160 removed the everyone, percentage and roles types: the document no longer knows them.
        JsonElement rollout = schemas.GetProperty("Rollout");
        rollout
            .GetProperty("oneOf")
            .EnumerateArray()
            .Select(s => s.GetProperty("$ref").GetString())
            .ShouldBe(["#/components/schemas/RulesRollout"]);
        JsonElement discriminator = rollout.GetProperty("discriminator");
        discriminator.GetProperty("propertyName").GetString().ShouldBe("type");
        discriminator
            .GetProperty("mapping")
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["rules"]);
        schemas
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldNotContain(name =>
                name == "EveryoneRollout" || name == "PercentageRollout" || name == "RolesRollout"
            );

        foreach (
            string owner in new[] { "UpdateEnvironmentConfigRequest", "EnvironmentConfigResponse" }
        )
        {
            schemas
                .GetProperty(owner)
                .GetProperty("properties")
                .GetProperty("rollout")
                .GetProperty("$ref")
                .GetString()
                .ShouldBe("#/components/schemas/Rollout", owner);
        }
    }

    [Fact]
    public async Task OpenApiDocument_DescribesTheRulesFormatWithoutExtraFieldsAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        (string Schema, string[] Fields, string[] Required)[] expected =
        [
            ("RulesRollout", ["type", "rules", "fallthrough"], ["type", "rules", "fallthrough"]),
            ("RolloutRule", ["conditions", "serve"], ["conditions", "serve"]),
            (
                "RolloutCondition",
                ["attribute", "operator", "values"],
                ["attribute", "operator", "values"]
            ),
            ("RolloutServe", ["variation", "split"], []),
            ("RolloutSplitEntry", ["variation", "weight"], ["variation", "weight"]),
        ];
        foreach ((string name, string[] fields, string[] required) in expected)
        {
            JsonElement schema = schemas.GetProperty(name);
            schema
                .GetProperty("properties")
                .EnumerateObject()
                .Select(p => p.Name)
                .ShouldBe(fields, name);
            (
                schema.TryGetProperty("required", out JsonElement listed)
                    ? listed.EnumerateArray().Select(r => r.GetString()!).ToArray()
                    : []
            ).ShouldBe(required, ignoreOrder: true, customMessage: name);
            schema.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse(name);
        }

        // A serve is exactly one of the two shapes.
        schemas
            .GetProperty("RolloutServe")
            .GetProperty("oneOf")
            .EnumerateArray()
            .Select(shape => shape.GetProperty("required").EnumerateArray().Single().GetString())
            .ShouldBe(["variation", "split"]);
        JsonElement split = schemas
            .GetProperty("RolloutServe")
            .GetProperty("properties")
            .GetProperty("split");
        split.GetProperty("minItems").GetInt32().ShouldBe(2);
        JsonElement weight = schemas
            .GetProperty("RolloutSplitEntry")
            .GetProperty("properties")
            .GetProperty("weight");
        (
            weight.GetProperty("minimum").GetDecimal(),
            weight.GetProperty("maximum").GetDecimal(),
            weight.GetProperty("multipleOf").GetDecimal()
        ).ShouldBe((0m, 100m, 0.01m));

        JsonElement condition = schemas.GetProperty("RolloutCondition").GetProperty("properties");
        condition.GetProperty("attribute").TryGetProperty("enum", out _).ShouldBeFalse();
        condition
            .GetProperty("operator")
            .GetProperty("enum")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ShouldBe([
                "in",
                "notIn",
                "startsWith",
                "endsWith",
                "contains",
                "greaterThan",
                "greaterThanOrEqual",
                "lessThan",
                "lessThanOrEqual",
            ]);
        condition
            .GetProperty("values")
            .GetProperty("items")
            .GetProperty("type")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ShouldBe(["boolean", "number", "string"], ignoreOrder: true);
    }

    private async Task<JsonDocument> OpenApiDocumentAsync() =>
        JsonDocument.Parse(await OpenApiDocuments.V1JsonAsync(Factory.Services));
}
