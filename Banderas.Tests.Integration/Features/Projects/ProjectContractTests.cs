using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Projects;

/// <summary>
/// Pins the Project and Environment JSON wire shapes with raw <see cref="JsonDocument"/> parsing:
/// exact field names, JSON types, and no extra fields.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ProjectContractTests : IntegrationTestBase
{
    public ProjectContractTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task ProjectResponse_ShapeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/v1/projects",
            new { key = "contract-project", name = "Contract Project" },
            JsonOptions
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument created = await ReadRawJsonAsync(response);
        AssertProjectShape(created.RootElement, "contract-project", "Contract Project");

        using JsonDocument fetched = await ReadRawJsonAsync(
            await Client.GetAsync("/api/v1/projects/contract-project")
        );
        AssertProjectShape(fetched.RootElement, "contract-project", "Contract Project");

        using JsonDocument list = await ReadRawJsonAsync(await Client.GetAsync("/api/v1/projects"));
        list.RootElement.ValueKind.ShouldBe(JsonValueKind.Array);
        JsonElement first = list.RootElement.EnumerateArray().First();
        AssertProjectShape(first, "contract-project", "Contract Project");
    }

    [Fact]
    public async Task EnvironmentResponse_ShapeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/v1/projects/default/environments",
            new
            {
                key = "contract-env",
                name = "Contract Env",
                isProduction = true,
            },
            JsonOptions
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument created = await ReadRawJsonAsync(response);
        AssertEnvironmentShape(created.RootElement, "contract-env", "Contract Env", true);

        using JsonDocument list = await ReadRawJsonAsync(
            await Client.GetAsync("/api/v1/projects/default/environments")
        );
        list.RootElement.ValueKind.ShouldBe(JsonValueKind.Array);
        JsonElement development = list
            .RootElement.EnumerateArray()
            .Single(e => e.GetProperty("key").GetString() == "development");
        AssertEnvironmentShape(development, "development", "Development", false);
    }

    private static void AssertProjectShape(JsonElement root, string key, string name)
    {
        root.EnumerateObject().Select(p => p.Name).ShouldBe(["key", "name", "createdAt"]);
        root.GetProperty("key").GetString().ShouldBe(key);
        root.GetProperty("name").GetString().ShouldBe(name);
        root.GetProperty("createdAt").ValueKind.ShouldBe(JsonValueKind.String);
        root.GetProperty("createdAt").TryGetDateTime(out _).ShouldBeTrue();
    }

    private static void AssertEnvironmentShape(
        JsonElement root,
        string key,
        string name,
        bool isProduction
    )
    {
        root.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["key", "name", "isProduction", "createdAt"]);
        root.GetProperty("key").GetString().ShouldBe(key);
        root.GetProperty("name").GetString().ShouldBe(name);
        root.GetProperty("isProduction").GetBoolean().ShouldBe(isProduction);
        root.GetProperty("createdAt").TryGetDateTime(out _).ShouldBeTrue();
    }
}
