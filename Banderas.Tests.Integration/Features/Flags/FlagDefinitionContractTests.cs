using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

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

    [Theory]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"treatment"}}""")]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"treatment","weight":12.34},{"variation":"control","weight":87.66}]}}"""
    )]
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"treatment"}}],"fallthrough":{"variation":"control"}}"""
    )]
    public async Task EnvironmentConfigResponse_ShapeAsync(string rollout)
    {
        await CreateContractFlagAsync();
        const string Route = $"{FlagsRoute}/contract.flag/environments/staging";
        (
            await Client.PutAsync(
                Route,
                new StringContent(
                    $$"""{"isOn":true,"offVariation":"control","rollout":{{rollout}}}""",
                    System.Text.Encoding.UTF8,
                    "application/json"
                )
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync(Route));
        JsonElement config = body.RootElement;
        config
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["environment", "isOn", "offVariation", "rollout"]);
        config.GetProperty("environment").GetString().ShouldBe("staging");
        config.GetProperty("isOn").ValueKind.ShouldBe(JsonValueKind.True);
        config.GetProperty("offVariation").GetString().ShouldBe("control");

        // The rollout round-trips as the JSON object sent, with exactly the rules fields. Postgres jsonb
        // reorders keys, at every level, so the order isn't part of the contract.
        JsonElement stored = config.GetProperty("rollout");
        stored.ValueKind.ShouldBe(JsonValueKind.Object);
        stored
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["type", "rules", "fallthrough"], ignoreOrder: true);
        using JsonDocument sent = JsonDocument.Parse(rollout);
        JsonElement.DeepEquals(stored, sent.RootElement).ShouldBeTrue(stored.GetRawText());
    }

    // Every rule the configure operation applies answers with this one shape: the menu checks, and since #118
    // the rollout rules too (length, the engine's parse, unknown fields), which the validator used to answer
    // without "type", "detail" and "instance". The change was accepted on #118. Since #157 an error inside a
    // `rules` rollout is keyed by its path.
    [Theory]
    [InlineData(
        """{"isOn":true,"offVariation":"nope","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"control"}}}""",
        "OffVariation"
    )]
    [InlineData(
        """{"isOn":true,"offVariation":"control","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"nope"}}}""",
        "Rollout.fallthrough.variation"
    )]
    [InlineData(
        """{"isOn":true,"offVariation":"control","rollout":{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":[]}],"serve":{"variation":"control"}}],"fallthrough":{"variation":"control"}}}""",
        "Rollout.rules[0].conditions[0].values"
    )]
    [InlineData(
        """{"isOn":true,"offVariation":"control","rollout":{"type":"gradual"}}""",
        "Rollout"
    )]
    [InlineData(
        """{"isOn":true,"offVariation":"control","rollout":{"type":"everyone","variation":"control"}}""",
        "Rollout"
    )]
    public async Task EnvironmentConfigRuleError_HasTheValidationProblemShapeAsync(
        string json,
        string field
    )
    {
        await CreateContractFlagAsync();

        HttpResponseMessage response = await Client.PutAsync(
            $"{FlagsRoute}/contract.flag/environments/staging",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertProblemContentType(response);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(
                ["type", "title", "status", "detail", "instance", "errors"],
                ignoreOrder: true
            );
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(400);
        body.RootElement.GetProperty("errors")
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe([field]);
        body.RootElement.GetProperty("errors")
            .GetProperty(field)
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Fact]
    public async Task VariationInUseConflict_ListsEachUseAsync()
    {
        await CreateContractFlagAsync();

        // Every new config uses "control" as its Off Variation and in its rollout's Fallthrough.
        HttpResponseMessage response = await Client.PutAsync(
            $"{FlagsRoute}/contract.flag",
            new StringContent(
                """{"name":"Contract Flag","variations":[{"key":"treatment","kind":"String","value":"\"green\""}]}""",
                System.Text.Encoding.UTF8,
                "application/json"
            )
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        AssertProblemContentType(response);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(
                ["type", "title", "status", "detail", "instance", "variationsInUse"],
                ignoreOrder: true
            );
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(409);

        JsonElement[] uses = [.. body.RootElement.GetProperty("variationsInUse").EnumerateArray()];
        uses.Length.ShouldBe(6);
        JsonElement use = uses[0];
        use.EnumerateObject().Select(p => p.Name).ShouldBe(["environment", "field", "variation"]);
        use.GetProperty("environment").ValueKind.ShouldBe(JsonValueKind.String);
        uses.Select(u => u.GetProperty("field").GetString())
            .Distinct()
            .ShouldBe(["offVariation", "rollout.fallthrough.variation"], ignoreOrder: true);
        uses.ShouldAllBe(u => u.GetProperty("variation").GetString() == "control");
    }

    private async Task CreateContractFlagAsync() =>
        (
            await Client.PostAsJsonAsync(
                FlagsRoute,
                new
                {
                    key = "contract.flag",
                    name = "Contract Flag",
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
            )
        ).EnsureSuccessStatusCode();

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
        flag.GetProperty("salt").GetString()!.ShouldMatch(@"^[0-9a-f]{32}\z");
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
            .ShouldBe(["type", "rules", "fallthrough"], ignoreOrder: true);
        rollout.GetProperty("type").GetString().ShouldBe("rules");
        rollout.GetProperty("rules").GetArrayLength().ShouldBe(0);
        rollout.GetProperty("fallthrough").GetProperty("variation").GetString().ShouldBe("control");
    }
}
