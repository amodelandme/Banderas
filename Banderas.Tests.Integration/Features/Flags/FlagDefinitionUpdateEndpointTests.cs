using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Evaluation;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// Updating a flag definition on <c>PUT /api/v1/projects/{project}/flags/{key}</c> (#90): rename, metadata
/// and Variations, the rules that protect the configs, and every status code.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagDefinitionUpdateEndpointTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string FlagKey = "checkout.new-header";
    private const string FlagRoute = $"{FlagsRoute}/{FlagKey}";

    private const string OnOffMenu = """
        [{"key":"off","kind":"Boolean","value":"false"},{"key":"on","kind":"Boolean","value":"true"}]
        """;

    public FlagDefinitionUpdateEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    private async Task CreateFlagAsync() =>
        (
            await PostJsonAsync(
                FlagsRoute,
                $$"""
                {"key":"{{FlagKey}}","name":"New header","description":"Old text",
                 "tags":["checkout"],"variations":{{OnOffMenu}}}
                """
            )
        ).EnsureSuccessStatusCode();

    private Task<HttpResponseMessage> PostJsonAsync(string route, string json) =>
        Client.PostAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));

    /// <summary>PUTs a raw JSON body, so tests control exactly which fields are present.</summary>
    private Task<HttpResponseMessage> PutAsync(string json, string route = FlagRoute) =>
        Client.PutAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));

    private Task<HttpResponseMessage> PutConfigAsync(string environment, string json) =>
        PutAsync(json, $"{FlagRoute}/environments/{environment}");

    private async Task<JsonElement> GetFlagAsync()
    {
        HttpResponseMessage response = await Client.GetAsync(FlagRoute);
        response.EnsureSuccessStatusCode();
        using JsonDocument doc = await ReadRawJsonAsync(response);
        return doc.RootElement.Clone();
    }

    private static string[] VariationKeys(JsonElement flag) =>
        [
            .. flag.GetProperty("variations")
                .EnumerateArray()
                .Select(v => v.GetProperty("key").GetString()!),
        ];

    // ---------------------------------------------------------------- 204

    [Fact]
    public async Task Put_ReplacesNameDescriptionTagsAndVariationsAsync()
    {
        await CreateFlagAsync();
        JsonElement before = await GetFlagAsync();

        HttpResponseMessage response = await PutAsync(
            """
            {"name":"  Shiny header ","description":" New text ","tags":["Checkout"," Header "],
             "variations":[{"key":"off","kind":"Boolean","value":"false"},
                           {"key":"on","kind":"Boolean","value":"true"}]}
            """
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        JsonElement flag = await GetFlagAsync();
        flag.GetProperty("name").GetString().ShouldBe("Shiny header");
        flag.GetProperty("description").GetString().ShouldBe("New text");
        flag.GetProperty("tags")
            .EnumerateArray()
            .Select(t => t.GetString())
            .ShouldBe(["checkout", "header"]);
        VariationKeys(flag).ShouldBe(["off", "on"]);
        flag.GetProperty("updatedAt")
            .GetDateTime()
            .ShouldBeGreaterThan(before.GetProperty("updatedAt").GetDateTime());
    }

    [Fact]
    public async Task Put_NameOnly_LeavesDescriptionTagsAndVariationsAsync()
    {
        await CreateFlagAsync();

        (await PutAsync("""{"name":"Renamed"}""")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        JsonElement flag = await GetFlagAsync();
        flag.GetProperty("name").GetString().ShouldBe("Renamed");
        flag.GetProperty("description").GetString().ShouldBe("Old text");
        flag.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ShouldBe(["checkout"]);
        VariationKeys(flag).ShouldBe(["off", "on"]);
    }

    [Fact]
    public async Task Put_EmptyDescriptionAndTags_ClearThemAsync()
    {
        await CreateFlagAsync();

        (
            await PutAsync("""{"name":"New header","description":"","tags":[]}""")
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        JsonElement flag = await GetFlagAsync();
        flag.GetProperty("description").ValueKind.ShouldBe(JsonValueKind.Null);
        flag.GetProperty("tags").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Put_RemovingAVariationNoConfigUses_IsAllowedAsync()
    {
        // New configs use only the first Variation ("off").
        await CreateFlagAsync();

        (
            await PutAsync(
                """{"name":"New header","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        JsonElement flag = await GetFlagAsync();
        VariationKeys(flag).ShouldBe(["off"]);
        flag.GetProperty("environments").GetArrayLength().ShouldBe(3);
    }

    [Fact]
    public async Task Put_NameOver200Characters_Returns400Async()
    {
        await CreateFlagAsync();

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(
            await PutAsync($$"""{"name":"{{new string('a', 201)}}"}""")
        );

        problem.Errors.ShouldContainKey("Name");
    }

    [Fact]
    public async Task Rename_KeepsTheKeySaltAndEveryUsersBucketAsync()
    {
        await CreateFlagAsync();
        (
            await PutConfigAsync(
                "production",
                """
                {"isOn":true,"offVariation":"off",
                 "rollout":{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}}}
                """
            )
        ).EnsureSuccessStatusCode();
        string[] users = [.. Enumerable.Range(0, 20).Select(i => $"user-{i}")];
        JsonElement before = await GetFlagAsync();
        string[] servedBefore = await EvaluateAllAsync(users);

        (await PutAsync("""{"name":"A brand new name"}""")).EnsureSuccessStatusCode();

        JsonElement after = await GetFlagAsync();
        after.GetProperty("key").GetString().ShouldBe(FlagKey);
        string salt = after.GetProperty("salt").GetString()!;
        salt.ShouldBe(before.GetProperty("salt").GetString());

        // The Bucket inputs are the Key, salt and user ID: the same before and after, so the same Buckets.
        foreach (string user in users)
        {
            Bucketing
                .GetBucket(after.GetProperty("key").GetString()!, salt, user)
                .ShouldBe(
                    Bucketing.GetBucket(
                        before.GetProperty("key").GetString()!,
                        before.GetProperty("salt").GetString()!,
                        user
                    )
                );
        }

        (await EvaluateAllAsync(users)).ShouldBe(servedBefore);
        servedBefore.ShouldContain("on");
        servedBefore.ShouldContain("off");
    }

    private async Task<string[]> EvaluateAllAsync(IEnumerable<string> users)
    {
        // A new key each call: the test evaluates before and after the rename, two keys in all.
        using HttpClient client = await CreateSdkKeyClientAsync("production");
        List<string> served = [];
        foreach (string user in users)
        {
            HttpResponseMessage response = await client.PostAsJsonAsync(
                $"/api/v1/projects/default/environments/production/flags/{FlagKey}/evaluate",
                new { userId = user }
            );
            response.EnsureSuccessStatusCode();
            using JsonDocument doc = await ReadRawJsonAsync(response);
            served.Add(doc.RootElement.GetProperty("variationKey").GetString()!);
        }

        return [.. served];
    }

    [Fact]
    public async Task Put_ChangingTheKind_WhileEveryConfigIsOff_IsAllowedAsync()
    {
        await CreateFlagAsync();

        (
            await PutAsync(
                """
                {"name":"New header","variations":[{"key":"off","kind":"String","value":"\"blue\""},
                                                    {"key":"on","kind":"String","value":"\"green\""}]}
                """
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        JsonElement flag = await GetFlagAsync();
        flag.GetProperty("variations")[0].GetProperty("kind").GetString().ShouldBe("String");
    }

    // ---------------------------------------------------------------- 409

    [Fact]
    public async Task Put_RemovingAVariationAConfigUses_Returns409ListingEachUseAsync()
    {
        await CreateFlagAsync();
        (
            await PutConfigAsync(
                "staging",
                """
                {"isOn":false,"offVariation":"off",
                 "rollout":{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}}
                """
            )
        ).EnsureSuccessStatusCode();
        (
            await PutConfigAsync(
                "production",
                """{"isOn":false,"offVariation":"on","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}"""
            )
        ).EnsureSuccessStatusCode();

        HttpResponseMessage response = await PutAsync(
            """{"name":"New header","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
        );

        ProblemDetails problem = await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        problem.Detail.ShouldNotBeNull().ShouldContain("'on'", Case.Sensitive);
        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] uses =
        [
            .. doc
                .RootElement.GetProperty("variationsInUse")
                .EnumerateArray()
                .Select(u =>
                    $"{u.GetProperty("environment").GetString()} {u.GetProperty("field").GetString()} {u.GetProperty("variation").GetString()}"
                ),
        ];
        uses.ShouldBe(
            [
                "staging rollout.rules[0].serve.variation on",
                "production offVariation on",
                "production rollout.fallthrough.variation on",
            ],
            ignoreOrder: true
        );
        VariationKeys(await GetFlagAsync()).ShouldBe(["off", "on"]);
    }

    [Fact]
    public async Task Put_ChangingTheKind_WhileAConfigIsOn_Returns409Async()
    {
        await CreateFlagAsync();
        (
            await PutConfigAsync(
                "production",
                """{"isOn":true,"offVariation":"off","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}"""
            )
        ).EnsureSuccessStatusCode();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await PutAsync(
                """
                {"name":"New header","variations":[{"key":"off","kind":"String","value":"\"blue\""},
                                                    {"key":"on","kind":"String","value":"\"green\""}]}
                """
            ),
            HttpStatusCode.Conflict
        );

        problem.Detail.ShouldNotBeNull().ShouldContain("production", Case.Sensitive);
        (await GetFlagAsync())
            .GetProperty("variations")[0]
            .GetProperty("kind")
            .GetString()
            .ShouldBe("Boolean");
    }

    [Fact]
    public async Task Put_ArchivedFlag_Returns409Async()
    {
        await CreateFlagAsync();
        (await Client.DeleteAsync(FlagRoute)).EnsureSuccessStatusCode();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await PutAsync("""{"name":"Renamed"}"""),
            HttpStatusCode.Conflict
        );
        problem.Detail.ShouldNotBeNull().ShouldContain("archived", Case.Sensitive);
    }

    [Fact]
    public async Task Put_ConcurrentEdit_Returns409Async()
    {
        // Another writer holds the Flag's row and commits a change while this PUT waits to save: the PUT's
        // update then finds a newer row version.
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other =
            await scope.DbContext.Database.BeginTransactionAsync();
        await scope.DbContext.Database.ExecuteSqlAsync(
            $"""UPDATE flag_definitions SET "Name" = 'Other writer' WHERE "Key" = {FlagKey}"""
        );

        Task<HttpResponseMessage> put = PutAsync("""{"name":"Renamed"}""");
        await Should.ThrowAsync<TimeoutException>(
            () => put.WaitAsync(TimeSpan.FromMilliseconds(500)),
            "The update should wait for the other writer's row lock."
        );
        await other.CommitAsync();

        ProblemDetails problem = await ReadProblemDetailsAsync(await put, HttpStatusCode.Conflict);
        problem
            .Detail.ShouldNotBeNull()
            .ShouldContain("modified by another request", Case.Sensitive);
        (await GetFlagAsync()).GetProperty("name").GetString().ShouldBe("Other writer");
    }

    [Fact]
    public async Task Put_WaitsForTheProjectLockAsync()
    {
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other =
            await scope.DbContext.Database.BeginTransactionAsync();
        await scope.DbContext.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Key" = 'default' FOR NO KEY UPDATE"""
        );

        Task<HttpResponseMessage> put = PutAsync("""{"name":"Renamed"}""");
        await Should.ThrowAsync<TimeoutException>(
            () => put.WaitAsync(TimeSpan.FromMilliseconds(500)),
            "The definition update should wait for the Project lock."
        );
        await other.CommitAsync();

        (await put).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---------------------------------------------------------------- 400

    [Theory]
    [InlineData("""{}""", "Name")]
    [InlineData("""{"name":"   "}""", "Name")]
    [InlineData("""{"name":"\u0000\u0001"}""", "Name")]
    [InlineData("""{"name":"Ok","variations":[]}""", "Variations")]
    [InlineData(
        """{"name":"Ok","variations":[{"key":"on","kind":"Boolean","value":"yes"}]}""",
        "Variations"
    )]
    [InlineData(
        """{"name":"Ok","variations":[{"key":"on\n","kind":"Boolean","value":"true"}]}""",
        "Variations"
    )]
    [InlineData("""{"name":"Ok","tags":["no spaces allowed"]}""", "Tags[0]")]
    public async Task Put_InvalidInput_Returns400Async(string json, string field)
    {
        await CreateFlagAsync();

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(
            await PutAsync(json)
        );

        problem.Errors.ShouldContainKey(field);
    }

    [Fact]
    public async Task Put_DescriptionOver500CharactersAfterCleaning_Returns400Async()
    {
        await CreateFlagAsync();

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(
            await PutAsync($$"""{"name":"Ok","description":"{{new string('a', 501)}}"}""")
        );

        problem.Errors.ShouldContainKey("Description");
    }

    [Theory]
    [InlineData("key")]
    [InlineData("salt")]
    public async Task Put_UnknownOrReadOnlyField_Returns400Async(string field)
    {
        await CreateFlagAsync();

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(
            await PutAsync($$"""{"name":"Ok","{{field}}":"x"}""")
        );

        problem.Errors.ShouldContainKey($"$.{field}");
        (await GetFlagAsync()).GetProperty("name").GetString().ShouldBe("New header");
    }

    [Theory]
    [InlineData("/api/v1/projects/Bad Key/flags/checkout.new-header")]
    [InlineData("/api/v1/projects/default/flags/Bad Key")]
    public async Task Put_MalformedRouteKey_Returns400Async(string route)
    {
        HttpResponseMessage response = await PutAsync("""{"name":"Ok"}""", route);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertProblemContentType(response);
    }

    // ---------------------------------------------------------------- 404

    [Theory]
    [InlineData("/api/v1/projects/missing/flags/checkout.new-header", "missing")]
    [InlineData("/api/v1/projects/default/flags/missing", "missing")]
    public async Task Put_UnknownProjectOrFlag_Returns404Async(string route, string missing)
    {
        await CreateFlagAsync();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await PutAsync("""{"name":"Ok"}""", route),
            HttpStatusCode.NotFound
        );

        problem.Detail.ShouldNotBeNull().ShouldContain(missing, Case.Sensitive);
    }
}
