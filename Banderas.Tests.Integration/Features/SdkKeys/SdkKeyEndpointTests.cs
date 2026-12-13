using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Api.Features.Audit;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.SdkKeys;

/// <summary>
/// Creating, listing and revoking SDK Keys on <c>…/environments/{environment}/keys</c> (#126): Admin only,
/// two active keys of each kind, revoke as a soft delete, and one audit entry per change, never the key.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class SdkKeyEndpointTests(BanderasApiFactory factory) : IntegrationTestBase(factory)
{
    private const string StagingKeys = "/api/v1/projects/default/environments/staging/keys";

    private Task<HttpResponseMessage> CreateAsync(object body, string route = StagingKeys) =>
        Client.PostAsJsonAsync(route, body);

    private async Task<JsonElement> CreateOkAsync(string kind = "Server", string? label = null)
    {
        HttpResponseMessage response = await CreateAsync(new { kind, label });
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        using JsonDocument body = await ReadRawJsonAsync(response);
        return body.RootElement.Clone();
    }

    private async Task<JsonElement[]> ListAsync(string route = StagingKeys)
    {
        HttpResponseMessage response = await Client.GetAsync(route);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument body = await ReadRawJsonAsync(response);
        return [.. body.RootElement.EnumerateArray().Select(e => e.Clone())];
    }

    private Task<HttpResponseMessage> RevokeAsync(string id) =>
        Client.DeleteAsync($"{StagingKeys}/{id}");

    // ---------------------------------------------------------------- Create

    [Theory]
    [InlineData("Server", "bnd_srv_")]
    [InlineData("client", "bnd_cli_")] // the kind is case-insensitive
    public async Task Create_Returns201WithTheKeyOnceAsync(string kind, string prefix)
    {
        HttpResponseMessage response = await CreateAsync(new { kind, label = "checkout api" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Headers.Location!.ToString().ShouldEndWith(StagingKeys, Case.Sensitive);
        using JsonDocument body = await ReadRawJsonAsync(response);
        string key = body.RootElement.GetProperty("key").GetString()!;
        key.ShouldStartWith(prefix, Case.Sensitive);
        body.RootElement.GetProperty("hint").GetString().ShouldBe(key[^4..]);
        body.RootElement.GetProperty("label").GetString().ShouldBe("checkout api");
    }

    [Fact]
    public async Task Create_CleansTheLabel_AndABlankOneIsNoLabelAsync()
    {
        JsonElement cleaned = await CreateOkAsync(label: "  web\u0007 shop ");
        JsonElement blank = await CreateOkAsync(label: "   ", kind: "Client");

        cleaned.GetProperty("label").GetString().ShouldBe("web shop");
        blank.GetProperty("label").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_ThirdActiveKeyOfAKind_Returns409Async()
    {
        await CreateOkAsync("Server");
        await CreateOkAsync("Server");
        await CreateOkAsync("Client"); // the limit is per kind

        HttpResponseMessage response = await CreateAsync(new { kind = "Server" });

        ProblemDetailsShouldSay(
            await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict),
            "revoke one first"
        );
    }

    [Fact]
    public async Task Create_AfterRevokingOne_IsAllowedAgainAsync()
    {
        JsonElement first = await CreateOkAsync();
        await CreateOkAsync();
        (await RevokeAsync(first.GetProperty("id").GetString()!)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        await CreateOkAsync();

        (await ListAsync()).Length.ShouldBe(3);
    }

    [Fact]
    public async Task Create_LimitIsPerEnvironmentAsync()
    {
        await CreateOkAsync();
        await CreateOkAsync();

        (
            await CreateAsync(
                new { kind = "Server" },
                "/api/v1/projects/default/environments/production/keys"
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("""{"kind":"Admin"}""", "Kind")]
    [InlineData("""{"kind":"0"}""", "Kind")]
    [InlineData("""{"label":"web"}""", "Kind")]
    [InlineData("""{"kind":"Server","label":"__LONG__"}""", "Label")]
    public async Task Create_InvalidBody_Returns400Async(string body, string field)
    {
        HttpResponseMessage response = await Client.PostAsync(
            StagingKeys,
            new StringContent(
                body.Replace("__LONG__", new string('a', 101), StringComparison.Ordinal),
                System.Text.Encoding.UTF8,
                "application/json"
            )
        );

        ValidationProblemDetailsShouldNameField(
            await ReadValidationProblemDetailsAsync(response),
            field
        );
    }

    [Fact]
    public async Task Create_UnknownField_Returns400Async()
    {
        // A client can't choose the key, or anything else the server sets.
        HttpResponseMessage response = await CreateAsync(
            new { kind = "Server", key = "bnd_srv_mine" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/v1/projects/nope/environments/staging/keys")]
    [InlineData("/api/v1/projects/default/environments/nope/keys")]
    public async Task UnknownProjectOrEnvironment_Returns404Async(string route)
    {
        (await CreateAsync(new { kind = "Server" }, route)).StatusCode.ShouldBe(
            HttpStatusCode.NotFound
        );
        (await Client.GetAsync(route)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- List

    [Fact]
    public async Task List_ShowsEachKeysHintKindLabelAndTimes_NeverTheKeyAsync()
    {
        JsonElement created = await CreateOkAsync("Client", "web");

        JsonElement listed = (await ListAsync()).ShouldHaveSingleItem();

        listed.GetProperty("id").GetString().ShouldBe(created.GetProperty("id").GetString());
        listed.GetProperty("kind").GetString().ShouldBe("Client");
        listed.GetProperty("label").GetString().ShouldBe("web");
        listed.GetProperty("hint").GetString().ShouldBe(created.GetProperty("hint").GetString());
        listed.TryGetProperty("key", out _).ShouldBeFalse();
        listed.GetRawText().ShouldNotContain(created.GetProperty("key").GetString()!);
    }

    [Fact]
    public async Task List_OnlyThisEnvironmentsKeys_RevokedOnesIncludedAsync()
    {
        JsonElement revoked = await CreateOkAsync();
        await RevokeAsync(revoked.GetProperty("id").GetString()!);
        await CreateAsync(
            new { kind = "Server" },
            "/api/v1/projects/default/environments/production/keys"
        );

        JsonElement listed = (await ListAsync()).ShouldHaveSingleItem();

        listed
            .GetProperty("revokedAt")
            .GetDateTime()
            .ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    // ---------------------------------------------------------------- Revoke

    [Fact]
    public async Task Revoke_Twice_IsStill204AndKeepsTheFirstTimeAsync()
    {
        string id = (await CreateOkAsync()).GetProperty("id").GetString()!;
        (await RevokeAsync(id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        DateTime first = (await ListAsync()).Single().GetProperty("revokedAt").GetDateTime();

        (await RevokeAsync(id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ListAsync()).Single().GetProperty("revokedAt").GetDateTime().ShouldBe(first);
    }

    [Fact]
    public async Task Revoke_UnknownId_OrAnotherEnvironmentsKey_Returns404Async()
    {
        HttpResponseMessage created = await CreateAsync(
            new { kind = "Server" },
            "/api/v1/projects/default/environments/production/keys"
        );
        using JsonDocument production = await ReadRawJsonAsync(created);
        string productionId = production.RootElement.GetProperty("id").GetString()!;

        (await RevokeAsync(Guid.NewGuid().ToString())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await ReadProblemDetailsAsync(await RevokeAsync(productionId), HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- Permissions

    [Theory]
    [InlineData("Viewer")]
    [InlineData("Editor")]
    public async Task EveryRoute_NotAnAdmin_Returns403Async(string role)
    {
        string id = (await CreateOkAsync()).GetProperty("id").GetString()!;
        using HttpClient client = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken(role));

        (await client.PostAsJsonAsync(StagingKeys, new { kind = "Server" })).StatusCode.ShouldBe(
            HttpStatusCode.Forbidden
        );
        (await client.GetAsync(StagingKeys)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.DeleteAsync($"{StagingKeys}/{id}")).StatusCode.ShouldBe(
            HttpStatusCode.Forbidden
        );
    }

    // ---------------------------------------------------------------- Audit

    [Fact]
    public async Task CreateAndRevoke_LeaveOneEntryEach_WithKindHintAndLabel_NeverTheKeyAsync()
    {
        JsonElement created = await CreateOkAsync("Server", "checkout");
        string id = created.GetProperty("id").GetString()!;
        string hint = created.GetProperty("hint").GetString()!;
        await RevokeAsync(id);
        await RevokeAsync(id); // changes nothing, so no entry

        HttpResponseMessage response = await Client.GetAsync("/api/v1/audit?limit=200");
        string raw = await response.Content.ReadAsStringAsync();
        raw.ShouldNotContain(created.GetProperty("key").GetString()!);
        AuditPageResponse page = (
            await response.Content.ReadFromJsonAsync<AuditPageResponse>(JsonOptions)
        )!;

        page.Entries.Select(e => e.Action).ShouldBe(["sdk_key.revoked", "sdk_key.created"]);
        foreach (AuditEntryResponse entry in page.Entries)
        {
            entry.Project.ShouldBe("default");
            entry.Environment.ShouldBe("staging");
            entry.Target.ShouldBe(id);
            entry.Actor.Id.ShouldBe(TestAuthentication.UserId);
        }

        ShouldBeJson(
            page.Entries[1].Changes,
            $$$"""
            {"kind":{"before":null,"after":"Server"},"hint":{"before":null,"after":"{{{hint}}}"},
             "label":{"before":null,"after":"checkout"}}
            """
        );
        ShouldBeJson(
            page.Entries[0].Changes,
            $$$"""
            {"kind":{"before":"Server","after":null},"hint":{"before":"{{{hint}}}","after":null},
             "label":{"before":"checkout","after":null}}
            """
        );
    }

    [Fact]
    public async Task Revoke_Concurrently_LeavesOneEntryAsync()
    {
        string id = (await CreateOkAsync()).GetProperty("id").GetString()!;

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => RevokeAsync(id))
        );

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.NoContent);
        HttpResponseMessage audit = await Client.GetAsync("/api/v1/audit?limit=200");
        AuditPageResponse page = (
            await audit.Content.ReadFromJsonAsync<AuditPageResponse>(JsonOptions)
        )!;
        page.Entries.Count(e => e.Action == "sdk_key.revoked").ShouldBe(1);
    }

    [Fact]
    public async Task Create_RefusedAt409_LeavesNoEntryAsync()
    {
        await CreateOkAsync();
        await CreateOkAsync();
        await CreateAsync(new { kind = "Server" });

        HttpResponseMessage response = await Client.GetAsync("/api/v1/audit?limit=200");
        AuditPageResponse page = (
            await response.Content.ReadFromJsonAsync<AuditPageResponse>(JsonOptions)
        )!;
        page.Entries.Count.ShouldBe(2);
    }

    private static void ProblemDetailsShouldSay(
        Microsoft.AspNetCore.Mvc.ProblemDetails problem,
        string text
    ) => problem.Detail.ShouldNotBeNull().ShouldContain(text, Case.Sensitive);

    private static void ValidationProblemDetailsShouldNameField(
        Microsoft.AspNetCore.Mvc.ValidationProblemDetails problem,
        string field
    ) => problem.Errors.Keys.ShouldContain(field);

    /// <summary>Compares JSON ignoring formatting and member order.</summary>
    private static void ShouldBeJson(JsonElement actual, string expected)
    {
        using JsonDocument expectedDocument = JsonDocument.Parse(expected);
        JsonElement
            .DeepEquals(actual, expectedDocument.RootElement)
            .ShouldBeTrue($"expected {expected.Trim()}, got {actual.GetRawText()}");
    }
}
