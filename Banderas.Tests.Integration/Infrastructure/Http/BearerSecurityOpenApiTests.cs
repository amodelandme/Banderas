using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// The OpenAPI document declares the people's JWT as an HTTP bearer scheme and requires it on every
/// management operation, so Scalar can send a token. The evaluate operation, anonymous until SDK Keys
/// (#126), requires nothing.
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
    public async Task OpenApiDocument_RequiresTheBearerSchemeOnManagementOperationsOnlyAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        List<string> secured = [];
        List<string> open = [];
        foreach (JsonProperty path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty operation in path.Value.EnumerateObject())
            {
                string name = $"{operation.Name.ToUpperInvariant()} {path.Name}";
                if (operation.Value.TryGetProperty("security", out JsonElement security))
                {
                    security
                        .EnumerateArray()
                        .Select(requirement =>
                            string.Join(",", requirement.EnumerateObject().Select(s => s.Name))
                        )
                        .ShouldBe(["Bearer"], name);
                    secured.Add(name);
                }
                else
                {
                    open.Add(name);
                }
            }
        }

        open.ShouldBe([$"POST {EvaluatePath}"]);
        secured.ShouldNotBeEmpty();
    }

    private async Task<JsonDocument> OpenApiDocumentAsync() =>
        JsonDocument.Parse(await OpenApiDocuments.V1JsonAsync(Factory.Services));
}
