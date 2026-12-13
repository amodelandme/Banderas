using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// The OpenAPI document declares the people's JWT and the applications' SDK Key as HTTP bearer schemes, and
/// requires the SDK Key on the evaluate operation and the JWT on every other, so Scalar can send either (#126).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class BearerSecurityOpenApiTests(BanderasApiFactory factory)
    : IntegrationTestBase(factory)
{
    private const string EvaluatePath =
        "/api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate";

    [Fact]
    public async Task OpenApiDocument_DeclaresAJwtBearerSchemeAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        JsonElement scheme = document
            .RootElement.GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("Bearer");
        scheme.GetProperty("type").GetString().ShouldBe("http");
        scheme.GetProperty("scheme").GetString().ShouldBe("bearer");
        scheme.GetProperty("bearerFormat").GetString().ShouldBe("JWT");
    }

    [Fact]
    public async Task OpenApiDocument_DeclaresAnSdkKeyBearerSchemeAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        JsonElement scheme = document
            .RootElement.GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("SdkKey");
        scheme.GetProperty("type").GetString().ShouldBe("http");
        scheme.GetProperty("scheme").GetString().ShouldBe("bearer");
    }

    [Fact]
    public async Task OpenApiDocument_RequiresTheSdkKeyOnEvaluateAndTheJwtElsewhereAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        Dictionary<string, string> schemes = [];
        foreach (JsonProperty path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty operation in path.Value.EnumerateObject())
            {
                string name = $"{operation.Name.ToUpperInvariant()} {path.Name}";
                schemes[name] = operation.Value.TryGetProperty("security", out JsonElement security)
                    ? string.Join(
                        ";",
                        security
                            .EnumerateArray()
                            .Select(requirement =>
                                string.Join(",", requirement.EnumerateObject().Select(s => s.Name))
                            )
                    )
                    : "(none)";
            }
        }

        schemes.ShouldNotBeEmpty();
        schemes.Where(s => s.Value != "Bearer").ShouldBe([new($"POST {EvaluatePath}", "SdkKey")]);
    }

    private async Task<JsonDocument> OpenApiDocumentAsync() =>
        JsonDocument.Parse(await OpenApiDocuments.V1JsonAsync(Factory.Services));
}
