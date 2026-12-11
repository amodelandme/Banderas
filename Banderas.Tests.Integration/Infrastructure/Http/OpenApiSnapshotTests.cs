using Banderas.Tests.Integration.Fixtures;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// The OpenAPI document is a public contract: any change to it, intended or not, fails this test until the
/// snapshot is updated. It says only that something changed; tests such as <c>RolloutOpenApiSchemaTests</c>
/// say what must stay true.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class OpenApiSnapshotTests : IntegrationTestBase
{
    public OpenApiSnapshotTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task OpenApiDocument_MatchesTheCommittedSnapshotAsync()
    {
        string json = await OpenApiDocuments.V1JsonAsync(Factory.Services);

        Snapshot.ShouldMatch(json, "openapi-v1.json");
    }
}
