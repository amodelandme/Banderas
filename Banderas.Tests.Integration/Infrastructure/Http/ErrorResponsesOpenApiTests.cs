using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// Contract: every operation in the OpenAPI document declares the responses the pipeline writes before a
/// controller runs (#145). An operation that requires a credential lists 401 and 403; every operation lists 429
/// with <c>Retry-After</c> (the only routes the rate limiter skips, the health probes, aren't in the document).
/// Each is a ProblemDetails. Checked across the whole document, so an endpoint added later without them fails.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ErrorResponsesOpenApiTests(BanderasApiFactory factory)
    : IntegrationTestBase(factory)
{
    private const string ProblemDetailsRef = "#/components/schemas/ProblemDetails";

    private const string EvaluatePath =
        "/api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate";

    [Fact]
    public async Task EveryOperationThatRequiresACredential_Lists401And403AsProblemDetailsAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        List<(string Name, JsonElement Operation)> secured =
        [
            .. Operations(document).Where(o => o.Operation.TryGetProperty("security", out _)),
        ];

        secured.ShouldNotBeEmpty();
        secured.Count.ShouldBe(Operations(document).Count());
        foreach ((string name, JsonElement operation) in secured)
        {
            JsonElement responses = operation.GetProperty("responses");
            ShouldBeProblem(responses, "401", name);
            ShouldBeProblem(responses, "403", name);
        }
    }

    [Fact]
    public async Task EveryOperation_Lists429WithRetryAfterAsProblemDetailsAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        foreach ((string name, JsonElement operation) in Operations(document))
        {
            JsonElement responses = operation.GetProperty("responses");
            ShouldBeProblem(responses, "429", name);

            JsonElement retryAfter = responses
                .GetProperty("429")
                .GetProperty("headers")
                .GetProperty("Retry-After");
            retryAfter.GetProperty("required").GetBoolean().ShouldBeTrue(name);
            retryAfter
                .GetProperty("schema")
                .GetProperty("type")
                .GetString()
                .ShouldBe("integer", name);
        }
    }

    [Fact]
    public async Task EvaluateOperation_Describes401And403ForTheSdkKeyAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        JsonElement responses = document
            .RootElement.GetProperty("paths")
            .GetProperty(EvaluatePath)
            .GetProperty("post")
            .GetProperty("responses");

        responses
            .GetProperty("401")
            .GetProperty("description")
            .GetString()
            .ShouldNotBeNull()
            .ShouldContain("SDK Key", Case.Sensitive);
        responses
            .GetProperty("403")
            .GetProperty("description")
            .GetString()
            .ShouldNotBeNull()
            .ShouldContain("SDK Key", Case.Sensitive);
    }

    [Fact]
    public async Task OpenApiDocument_HasTheProblemDetailsSchemaTheResponsesReferenceAsync()
    {
        using JsonDocument document = await OpenApiDocumentAsync();

        JsonElement properties = document
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("ProblemDetails")
            .GetProperty("properties");
        foreach (string member in new[] { "type", "title", "status", "detail", "instance" })
        {
            properties.TryGetProperty(member, out _).ShouldBeTrue(member);
        }
    }

    private static void ShouldBeProblem(JsonElement responses, string status, string operation)
    {
        responses
            .TryGetProperty(status, out JsonElement response)
            .ShouldBeTrue($"{operation} lists no {status}");
        response.GetProperty("description").GetString().ShouldNotBeNullOrWhiteSpace(operation);

        JsonElement content = response.GetProperty("content");
        content
            .EnumerateObject()
            .Select(media => media.Name)
            .ShouldBe(["application/problem+json"], $"{operation} {status}");
        content
            .GetProperty("application/problem+json")
            .GetProperty("schema")
            .GetProperty("$ref")
            .GetString()
            .ShouldBe(ProblemDetailsRef, $"{operation} {status}");
    }

    private static IEnumerable<(string Name, JsonElement Operation)> Operations(
        JsonDocument document
    ) =>
        document
            .RootElement.GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path =>
                path.Value.EnumerateObject()
                    .Select(operation =>
                        ($"{operation.Name.ToUpperInvariant()} {path.Name}", operation.Value)
                    )
            );

    private async Task<JsonDocument> OpenApiDocumentAsync() =>
        JsonDocument.Parse(await OpenApiDocuments.V1JsonAsync(Factory.Services));
}
