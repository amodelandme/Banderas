using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration;

/// <summary>
/// Pins the Flag (definition + environment configs) JSON wire shape with raw <see cref="JsonDocument"/>
/// parsing: exact field names, JSON types, and no extra fields (#88).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagDefinitionContractTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";

    private static readonly string[] Tags = ["contract"];

    public FlagDefinitionContractTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task FlagDefinitionResponse_ShapeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            FlagsRoute,
            new
            {
                key = "contract.flag",
                name = "Contract Flag",
                description = "Pins the shape.",
                tags = Tags,
                variations = new[]
                {
                    new
                    {
                        key = "control",
                        kind = "String",
                        value = "\"blue\"",
                    },
                    new
                    {
                        key = "treatment",
                        kind = "String",
                        value = "\"green\"",
                    },
                },
            },
            JsonOptions
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument created = await ReadRawJsonAsync(response);
        AssertFlagShape(created.RootElement);

        using JsonDocument fetched = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/contract.flag")
        );
        AssertFlagShape(fetched.RootElement);

        using JsonDocument list = await ReadRawJsonAsync(await Client.GetAsync(FlagsRoute));
        list.RootElement.ValueKind.ShouldBe(JsonValueKind.Array);
        AssertFlagShape(list.RootElement.EnumerateArray().Single());
    }

    private static void AssertFlagShape(JsonElement flag)
    {
        flag.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe([
                "key",
                "name",
                "description",
                "tags",
                "variations",
                "salt",
                "createdAt",
                "updatedAt",
                "environments",
            ]);
        flag.GetProperty("key").GetString().ShouldBe("contract.flag");
        flag.GetProperty("name").GetString().ShouldBe("Contract Flag");
        flag.GetProperty("description").GetString().ShouldBe("Pins the shape.");
        flag.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ShouldBe(["contract"]);
        flag.GetProperty("salt").GetString()!.ShouldMatch("^[0-9a-f]{32}$");
        flag.GetProperty("createdAt").TryGetDateTime(out _).ShouldBeTrue();
        flag.GetProperty("updatedAt").TryGetDateTime(out _).ShouldBeTrue();

        JsonElement variation = flag.GetProperty("variations").EnumerateArray().First();
        variation.EnumerateObject().Select(p => p.Name).ShouldBe(["key", "kind", "value"]);
        variation.GetProperty("key").GetString().ShouldBe("control");
        variation.GetProperty("kind").GetString().ShouldBe("String");
        variation.GetProperty("value").GetString().ShouldBe("\"blue\"");

        JsonElement[] configs = [.. flag.GetProperty("environments").EnumerateArray()];
        configs.Length.ShouldBe(3);
        JsonElement config = configs[0];
        config
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["environment", "isOn", "offVariation", "rollout"]);
        config.GetProperty("environment").GetString().ShouldBe("development");
        config.GetProperty("isOn").ValueKind.ShouldBe(JsonValueKind.False);
        config.GetProperty("offVariation").GetString().ShouldBe("control");

        // The rollout is a JSON object, not an escaped string.
        JsonElement rollout = config.GetProperty("rollout");
        rollout.ValueKind.ShouldBe(JsonValueKind.Object);
        rollout
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["type", "variation"], ignoreOrder: true);
        rollout.GetProperty("type").GetString().ShouldBe("everyone");
        rollout.GetProperty("variation").GetString().ShouldBe("control");
    }
}
