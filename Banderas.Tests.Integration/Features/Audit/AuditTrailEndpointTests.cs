using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Api.Features.Audit;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Audit;

/// <summary>
/// The audit trail (#125, seam 1): each management action over HTTP leaves exactly one entry, read back through
/// <c>GET /api/v1/audit</c>; a change that fails leaves none.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AuditTrailEndpointTests : IntegrationTestBase
{
    private const string AuditRoute = "/api/v1/audit";
    private const string ProjectsRoute = "/api/v1/projects";
    private const string FlagsRoute = $"{ProjectsRoute}/default/flags";

    private static readonly string[] UiTag = ["ui"];

    public AuditTrailEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    // ---------------------------------------------------------------- Projects and Environments

    [Fact]
    public async Task CreateProject_LeavesOneEntryWithEveryFieldAsCreatedAsync()
    {
        (
            await Client.PostAsJsonAsync(
                ProjectsRoute,
                new { key = "payments", name = " Payments\u0007 " },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Created);

        AuditEntryResponse entry = (await ReadAuditAsync()).ShouldHaveSingleItem();
        entry.Action.ShouldBe("project.created");
        entry.Actor.Id.ShouldBe(TestAuthentication.UserId);
        entry.Actor.Name.ShouldBe("Test User");
        entry.Project.ShouldBe("payments");
        entry.Environment.ShouldBeNull();
        entry.Target.ShouldBe("payments");
        entry.OccurredAt.ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        ShouldBeJson(
            entry.Changes,
            """
            {"key":{"before":null,"after":"payments"},"name":{"before":null,"after":"Payments"}}
            """
        );
    }

    [Fact]
    public async Task CreateEnvironment_LeavesOneEntryInItsProjectAsync()
    {
        (
            await Client.PostAsJsonAsync(
                $"{ProjectsRoute}/default/environments",
                new
                {
                    key = "qa",
                    name = "QA",
                    isProduction = true,
                },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Created);

        AuditEntryResponse entry = (await ReadAuditAsync()).ShouldHaveSingleItem();
        entry.Action.ShouldBe("environment.created");
        entry.Project.ShouldBe("default");
        entry.Environment.ShouldBe("qa");
        entry.Target.ShouldBe("qa");
        ShouldBeJson(
            entry.Changes,
            """
            {
              "key": {"before": null, "after": "qa"},
              "name": {"before": null, "after": "QA"},
              "isProduction": {"before": null, "after": true}
            }
            """
        );
    }

    // ---------------------------------------------------------------- Flags

    [Fact]
    public async Task CreateFlag_LeavesOneEntryWithTheDefinitionOnlyAsync()
    {
        await CreateFlagAsync("checkout.header");

        AuditEntryResponse entry = (await ReadAuditAsync()).ShouldHaveSingleItem();
        entry.Action.ShouldBe("flag.created");
        entry.Project.ShouldBe("default");
        entry.Environment.ShouldBeNull();
        entry.Target.ShouldBe("checkout.header");
        ShouldBeJson(
            entry.Changes,
            """
            {
              "key": {"before": null, "after": "checkout.header"},
              "name": {"before": null, "after": "Header"},
              "description": {"before": null, "after": "New header"},
              "tags": {"before": null, "after": ["ui"]},
              "variations": {"before": null, "after": [
                {"key": "off", "kind": "Boolean", "value": "false"},
                {"key": "on", "kind": "Boolean", "value": "true"}
              ]}
            }
            """
        );
    }

    [Fact]
    public async Task UpdateFlag_LeavesOneEntryWithOnlyTheChangedFieldsAsync()
    {
        await CreateFlagAsync("checkout.header");

        (
            await Client.PutAsJsonAsync(
                $"{FlagsRoute}/checkout.header",
                new { name = "Renamed", tags = UiTag },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        IReadOnlyList<AuditEntryResponse> entries = await ReadAuditAsync();
        entries.Select(e => e.Action).ShouldBe(["flag.updated", "flag.created"]);
        entries[0].Target.ShouldBe("checkout.header");
        ShouldBeJson(entries[0].Changes, """{"name": {"before": "Header", "after": "Renamed"}}""");
    }

    [Fact]
    public async Task UpdateFlag_ThatChangesNothing_StillLeavesOneEntryAsync()
    {
        await CreateFlagAsync("checkout.header");

        (
            await Client.PutAsJsonAsync(
                $"{FlagsRoute}/checkout.header",
                new { name = "Header" },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        AuditEntryResponse entry = (await ReadAuditAsync())[0];
        entry.Action.ShouldBe("flag.updated");
        ShouldBeJson(entry.Changes, "{}");
    }

    [Fact]
    public async Task ArchiveFlag_LeavesOneEntryAsync()
    {
        await CreateFlagAsync("checkout.header");

        (await Client.DeleteAsync($"{FlagsRoute}/checkout.header")).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        IReadOnlyList<AuditEntryResponse> entries = await ReadAuditAsync();
        entries.Select(e => e.Action).ShouldBe(["flag.archived", "flag.created"]);
        entries[0].Target.ShouldBe("checkout.header");
        ShouldBeJson(entries[0].Changes, """{"isArchived": {"before": false, "after": true}}""");
    }

    [Fact]
    public async Task UpdateConfig_LeavesOneEntryInItsEnvironmentWithTheRolloutAsAnObjectAsync()
    {
        await CreateFlagAsync("checkout.header");

        (
            await Client.PutAsJsonAsync(
                $"{FlagsRoute}/checkout.header/environments/staging",
                new
                {
                    isOn = true,
                    offVariation = "off",
                    rollout = new
                    {
                        type = "rules",
                        rules = Array.Empty<object>(),
                        fallthrough = new
                        {
                            split = new object[]
                            {
                                new { variation = "on", weight = 25 },
                                new { variation = "off", weight = 75 },
                            },
                        },
                    },
                },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        IReadOnlyList<AuditEntryResponse> entries = await ReadAuditAsync();
        entries.Select(e => e.Action).ShouldBe(["flag.config.updated", "flag.created"]);
        AuditEntryResponse entry = entries[0];
        entry.Project.ShouldBe("default");
        entry.Environment.ShouldBe("staging");
        entry.Target.ShouldBe("checkout.header");
        ShouldBeJson(
            entry.Changes,
            """
            {
              "isOn": {"before": false, "after": true},
              "rollout": {
                "before": {"type": "rules", "rules": [], "fallthrough": {"variation": "off"}},
                "after": {"type": "rules", "rules": [], "fallthrough": {"split": [
                  {"variation": "on", "weight": 25}, {"variation": "off", "weight": 75}]}}
              }
            }
            """
        );
    }

    [Fact]
    public async Task Entries_RecordTheActorOfEachChangeAsync()
    {
        using HttpClient editor = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken("Editor", userId: "editor-7", name: "Grace"));

        (
            await editor.PostAsJsonAsync(FlagsRoute, FlagBody("checkout.header"), JsonOptions)
        ).StatusCode.ShouldBe(HttpStatusCode.Created);

        AuditEntryResponse entry = (await ReadAuditAsync()).ShouldHaveSingleItem();
        entry.Actor.ShouldBe(new AuditActorResponse("editor-7", "Grace"));
    }

    // ---------------------------------------------------------------- Failed changes

    public static TheoryData<string, string, string, string?, int> FailedChanges() =>
        new()
        {
            {
                "duplicate Project",
                "POST",
                ProjectsRoute,
                """{"key":"default","name":"Again"}""",
                409
            },
            { "invalid Project", "POST", ProjectsRoute, """{"key":"Bad Key","name":"X"}""", 400 },
            {
                "duplicate Environment",
                "POST",
                $"{ProjectsRoute}/default/environments",
                """{"key":"staging","name":"Again","isProduction":false}""",
                409
            },
            { "duplicate Flag", "POST", FlagsRoute, FlagJson("checkout.header"), 409 },
            {
                "invalid Flag",
                "POST",
                FlagsRoute,
                """{"key":"x","name":"","variations":[]}""",
                400
            },
            {
                "update removing a used Variation",
                "PUT",
                $"{FlagsRoute}/checkout.header",
                """{"name":"Header","variations":[{"key":"on","kind":"Boolean","value":"true"}]}""",
                409
            },
            {
                "invalid config",
                "PUT",
                $"{FlagsRoute}/checkout.header/environments/staging",
                """{"isOn":true,"offVariation":"missing","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}""",
                400
            },
            { "archive an archived Flag", "DELETE", $"{FlagsRoute}/checkout.archived", null, 409 },
        };

    [Theory]
    [MemberData(nameof(FailedChanges))]
    public async Task FailedChange_LeavesNoEntryAsync(
        string change,
        string method,
        string route,
        string? body,
        int status
    )
    {
        await CreateFlagAsync("checkout.header");
        await CreateFlagAsync("checkout.archived");
        (await Client.DeleteAsync($"{FlagsRoute}/checkout.archived")).EnsureSuccessStatusCode();
        long[] before = [.. (await ReadAuditAsync()).Select(e => e.Id)];

        using HttpRequestMessage request = new(new HttpMethod(method), route);
        if (body is not null)
        {
            request.Content = new StringContent(
                body,
                System.Text.Encoding.UTF8,
                "application/json"
            );
        }

        HttpResponseMessage response = await Client.SendAsync(request);

        ((int)response.StatusCode).ShouldBe(status, change);
        (await ReadAuditAsync()).Select(e => e.Id).ShouldBe(before, change);
    }

    private async Task CreateFlagAsync(string key) =>
        (await Client.PostAsJsonAsync(FlagsRoute, FlagBody(key), JsonOptions)).StatusCode.ShouldBe(
            HttpStatusCode.Created
        );

    private static object FlagBody(string key) =>
        new
        {
            key,
            name = "Header",
            description = "New header",
            tags = UiTag,
            variations = new[]
            {
                new
                {
                    key = "off",
                    kind = "Boolean",
                    value = "false",
                },
                new
                {
                    key = "on",
                    kind = "Boolean",
                    value = "true",
                },
            },
        };

    private static string FlagJson(string key) => JsonSerializer.Serialize(FlagBody(key));

    /// <summary>Reads the whole log, newest first.</summary>
    private async Task<IReadOnlyList<AuditEntryResponse>> ReadAuditAsync()
    {
        AuditPageResponse? page = await Client.GetFromJsonAsync<AuditPageResponse>(
            $"{AuditRoute}?limit=200",
            JsonOptions
        );
        page.ShouldNotBeNull();
        page!.NextBefore.ShouldBeNull("the test reads the whole log in one page");
        return page.Entries;
    }

    /// <summary>Compares JSON ignoring formatting and member order.</summary>
    private static void ShouldBeJson(JsonElement actual, string expected)
    {
        using JsonDocument expectedDocument = JsonDocument.Parse(expected);
        JsonElement
            .DeepEquals(actual, expectedDocument.RootElement)
            .ShouldBeTrue($"expected {expected.Trim()}, got {actual.GetRawText()}");
    }
}
