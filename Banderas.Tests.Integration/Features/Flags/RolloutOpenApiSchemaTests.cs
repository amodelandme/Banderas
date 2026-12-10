using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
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
    public async Task OpenApiDocument_DescribesTheRolloutAsOneOfThreeTypesAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        JsonElement rollout = schemas.GetProperty("Rollout");
        rollout
            .GetProperty("oneOf")
            .EnumerateArray()
            .Select(s => s.GetProperty("$ref").GetString())
            .ShouldBe([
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

    private async Task<JsonDocument> OpenApiDocumentAsync()
    {
        IOpenApiDocumentProvider provider =
            Factory.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        OpenApiDocument document = await provider.GetOpenApiDocumentAsync();
        string json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1);

        return JsonDocument.Parse(json);
    }
}
