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
    public async Task OpenApiDocument_DescribesTheRolloutAsOneOfFourTypesAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        JsonElement rollout = schemas.GetProperty("Rollout");
        rollout
            .GetProperty("oneOf")
            .EnumerateArray()
            .Select(s => s.GetProperty("$ref").GetString())
            .ShouldBe([
                "#/components/schemas/RulesRollout",
                "#/components/schemas/EveryoneRollout",
                "#/components/schemas/PercentageRollout",
                "#/components/schemas/RolesRollout",
            ]);
        rollout
            .GetProperty("discriminator")
            .GetProperty("propertyName")
            .GetString()
            .ShouldBe("type");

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

        (string Schema, string[] Fields)[] expected =
        [
            ("RulesRollout", ["type", "rules", "fallthrough"]),
            ("RolloutRule", ["conditions", "serve"]),
            ("RolloutCondition", ["attribute", "operator", "values"]),
            ("RolloutServe", ["variation"]),
        ];
        foreach ((string name, string[] fields) in expected)
        {
            JsonElement schema = schemas.GetProperty(name);
            schema
                .GetProperty("properties")
                .EnumerateObject()
                .Select(p => p.Name)
                .ShouldBe(fields, name);
            schema
                .GetProperty("required")
                .EnumerateArray()
                .Select(r => r.GetString())
                .ShouldBe(fields, ignoreOrder: true, customMessage: name);
            schema.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse(name);
        }

        JsonElement condition = schemas.GetProperty("RolloutCondition").GetProperty("properties");
        condition
            .GetProperty("attribute")
            .GetProperty("enum")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ShouldBe(["userId", "roles"]);
        condition
            .GetProperty("operator")
            .GetProperty("enum")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ShouldBe(["in", "notIn"]);
    }

    private async Task<JsonDocument> OpenApiDocumentAsync() =>
        JsonDocument.Parse(await OpenApiDocuments.V1JsonAsync(Factory.Services));
}
