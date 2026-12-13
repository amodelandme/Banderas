using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Banderas.Api.Features.Audit;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Audit;

/// <summary>
/// <c>GET /api/v1/audit</c> (#125, seam 2): each filter, newest first, the keyset cursor and the query's
/// validation. Who may call it is in <c>PermissionMatrixTests</c>; the wire format in
/// <see cref="AuditContractTests"/>.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AuditQueryEndpointTests : IntegrationTestBase
{
    private const string AuditRoute = "/api/v1/audit";
    private const string ProjectsRoute = "/api/v1/projects";

    public AuditQueryEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task Get_ListsEntriesNewestFirstAsync()
    {
        await CreateProjectAsync("one");
        await CreateProjectAsync("two");
        await CreateProjectAsync("three");

        AuditPageResponse page = await GetAsync("");

        page.Entries.Select(e => e.Target).ShouldBe(["three", "two", "one"]);
        page.Entries.Select(e => e.Id).ShouldBeInOrder(SortDirection.Descending);
        page.NextBefore.ShouldBeNull();
    }

    [Fact]
    public async Task Get_ByProjectAndEnvironment_ReturnsOnlyMatchingEntriesAsync()
    {
        await CreateProjectAsync("payments");
        await CreateEnvironmentAsync("payments", "qa");
        await CreateEnvironmentAsync("default", "qa");

        (await GetAsync("?project=payments"))
            .Entries.Select(e => (e.Action, e.Project, e.Target))
            .ShouldBe([
                ("environment.created", "payments", "qa"),
                ("project.created", "payments", "payments"),
            ]);

        (await GetAsync("?environment=qa"))
            .Entries.Select(e => e.Project)
            .ShouldBe(["default", "payments"]);

        (await GetAsync("?project=default&environment=qa"))
            .Entries.ShouldHaveSingleItem()
            .Project.ShouldBe("default");
    }

    [Fact]
    public async Task Get_ByTarget_ReturnsOnlyEntriesAboutItAsync()
    {
        await CreateProjectAsync("payments");
        await CreateProjectAsync("billing");

        (await GetAsync("?target=billing"))
            .Entries.ShouldHaveSingleItem()
            .Target.ShouldBe("billing");
    }

    [Fact]
    public async Task Get_ByActor_ReturnsOnlyTheirEntriesAsync()
    {
        await CreateProjectAsync("payments");
        using HttpClient other = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken("Admin", userId: "admin-2", name: "Lin"));
        (
            await other.PostAsJsonAsync(ProjectsRoute, new { key = "billing", name = "B" })
        ).EnsureSuccessStatusCode();

        AuditEntryResponse entry = (
            await GetAsync("?actor=admin-2")
        ).Entries.ShouldHaveSingleItem();
        entry.Target.ShouldBe("billing");
        entry.Actor.ShouldBe(new AuditActorResponse("admin-2", "Lin"));

        (await GetAsync("?actor=nobody")).Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_FromAndTo_AreInclusiveTimeBoundsAsync()
    {
        await CreateProjectAsync("one");
        await CreateProjectAsync("two");
        await CreateProjectAsync("three");
        IReadOnlyList<AuditEntryResponse> all = (await GetAsync("")).Entries;
        DateTime two = all.Single(e => e.Target == "two").OccurredAt;

        (await GetAsync($"?from={Time(two)}"))
            .Entries.Select(e => e.Target)
            .ShouldBe(["three", "two"]);
        (await GetAsync($"?to={Time(two)}")).Entries.Select(e => e.Target).ShouldBe(["two", "one"]);
        (await GetAsync($"?from={Time(two)}&to={Time(two)}"))
            .Entries.ShouldHaveSingleItem()
            .Target.ShouldBe("two");
    }

    [Fact]
    public async Task Get_PagesWithTheCursorUntilNextBeforeIsNullAsync()
    {
        string[] keys = ["p1", "p2", "p3", "p4", "p5"];
        foreach (string key in keys)
        {
            await CreateProjectAsync(key);
        }

        AuditPageResponse first = await GetAsync("?limit=2");
        first.Entries.Select(e => e.Target).ShouldBe(["p5", "p4"]);
        first.NextBefore.ShouldBe(first.Entries[^1].Id);

        AuditPageResponse second = await GetAsync($"?limit=2&before={first.NextBefore}");
        second.Entries.Select(e => e.Target).ShouldBe(["p3", "p2"]);
        second.NextBefore.ShouldBe(second.Entries[^1].Id);

        AuditPageResponse last = await GetAsync($"?limit=2&before={second.NextBefore}");
        last.Entries.Select(e => e.Target).ShouldBe(["p1"]);
        last.NextBefore.ShouldBeNull();
    }

    [Fact]
    public async Task Get_APageThatEndsTheLog_HasNoCursorAsync()
    {
        await CreateProjectAsync("p1");
        await CreateProjectAsync("p2");

        AuditPageResponse page = await GetAsync("?limit=2");

        page.Entries.Count.ShouldBe(2);
        page.NextBefore.ShouldBeNull();
    }

    [Fact]
    public async Task Get_EntriesAddedWhilePaging_DoNotShiftTheNextPageAsync()
    {
        await CreateProjectAsync("p1");
        await CreateProjectAsync("p2");
        await CreateProjectAsync("p3");
        AuditPageResponse first = await GetAsync("?limit=2");

        await CreateProjectAsync("p4"); // arrives during an incident, between two page reads

        (await GetAsync($"?limit=2&before={first.NextBefore}"))
            .Entries.Select(e => e.Target)
            .ShouldBe(["p1"]);
    }

    [Theory]
    [InlineData("?limit=0", "Limit")]
    [InlineData("?limit=201", "Limit")]
    [InlineData("?before=0", "Before")]
    [InlineData("?from=2026-12-02T00:00:00Z&to=2026-12-01T00:00:00Z", "From")]
    public async Task Get_InvalidQuery_Returns400Async(string query, string field)
    {
        HttpResponseMessage response = await Client.GetAsync(AuditRoute + query);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadValidationProblemDetailsAsync(response)).Errors.Keys.ShouldBe([field]);
    }

    private async Task<AuditPageResponse> GetAsync(string query)
    {
        AuditPageResponse? page = await Client.GetFromJsonAsync<AuditPageResponse>(
            AuditRoute + query,
            JsonOptions
        );
        page.ShouldNotBeNull();
        return page!;
    }

    private async Task CreateProjectAsync(string key) =>
        (
            await Client.PostAsJsonAsync(ProjectsRoute, new { key, name = key.ToUpperInvariant() })
        ).EnsureSuccessStatusCode();

    private async Task CreateEnvironmentAsync(string project, string key) =>
        (
            await Client.PostAsJsonAsync(
                $"{ProjectsRoute}/{project}/environments",
                new
                {
                    key,
                    name = key,
                    isProduction = false,
                }
            )
        ).EnsureSuccessStatusCode();

    /// <summary>A UTC time as a query value, to the tick, with its <c>Z</c>.</summary>
    private static string Time(DateTime utc) =>
        Uri.EscapeDataString(utc.ToString("O", CultureInfo.InvariantCulture));
}
