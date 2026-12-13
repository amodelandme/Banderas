using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.SdkKeys;

/// <summary>
/// Pins the SDK Key JSON wire shapes with raw <see cref="JsonDocument"/> parsing: exact field names, JSON types,
/// no extra fields. Only the create response has <c>key</c>; no response ever has the hash.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class SdkKeyContractTests(BanderasApiFactory factory) : IntegrationTestBase(factory)
{
    private const string StagingKeys = "/api/v1/projects/default/environments/staging/keys";

    [Fact]
    public async Task CreatedSdkKeyResponse_ShapeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            StagingKeys,
            new { kind = "Server", label = "api" }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement root = body.RootElement;
        root.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["id", "kind", "label", "hint", "key", "createdAt"]);
        Guid.TryParse(root.GetProperty("id").GetString(), out _).ShouldBeTrue();
        root.GetProperty("kind").GetString().ShouldBe("Server");
        root.GetProperty("label").GetString().ShouldBe("api");
        root.GetProperty("hint").GetString()!.Length.ShouldBe(4);
        root.GetProperty("key").ValueKind.ShouldBe(JsonValueKind.String);
        root.GetProperty("createdAt").ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Fact]
    public async Task SdkKeyResponse_ShapeAsync()
    {
        (
            await Client.PostAsJsonAsync(StagingKeys, new { kind = "Client" })
        ).EnsureSuccessStatusCode();

        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync(StagingKeys));

        body.RootElement.ValueKind.ShouldBe(JsonValueKind.Array);
        JsonElement key = body.RootElement.EnumerateArray().ShouldHaveSingleItem();
        key.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["id", "kind", "label", "hint", "createdAt", "lastUsedAt", "revokedAt"]);
        key.GetProperty("kind").GetString().ShouldBe("Client");
        key.GetProperty("label").ValueKind.ShouldBe(JsonValueKind.Null);
        key.GetProperty("lastUsedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        key.GetProperty("revokedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
