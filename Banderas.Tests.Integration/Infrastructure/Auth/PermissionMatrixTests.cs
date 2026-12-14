using System.Net;
using System.Net.Http.Json;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Auth;

/// <summary>
/// The permissions matrix of #122 (ticket 2/6), each role × each management endpoint: a role the matrix
/// allows gets the endpoint's 2xx, any other gets a 403 ProblemDetails. Role-only rows are answered by the
/// route's policy; the production rows by the services: <c>FlagConfigService</c> for configs (ADR-0012),
/// <c>FlagService</c> for Variations production uses (#148).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class PermissionMatrixTests : IntegrationTestBase
{
    private const string Projects = "/api/v1/projects";
    private const string Flags = $"{Projects}/default/flags";
    private const string FlagKey = "checkout.new-header";
    private const string Flag = $"{Flags}/{FlagKey}";
    private const string PolicyForbiddenDetail = "You don't have permission to do this.";
    private const string ProductionConfigDetail =
        "Only an Admin can change a Flag's config in 'production', an Environment marked as production.";
    private const string ProductionVariationDetail =
        "Only an Admin can change the value of a Variation that an Environment marked as production uses: "
        + "'off' in 'production'.";

    private static readonly string[] Roles = ["Viewer", "Editor", "Admin"];

    // Before Endpoints, which uses it: static fields initialize in textual order.
    private static readonly object TurnOn = new
    {
        isOn = true,
        offVariation = "off",
        rollout = new
        {
            type = "rules",
            rules = Array.Empty<object>(),
            fallthrough = new { variation = "on" },
        },
    };

    /// <summary>
    /// Every management endpoint, with the least role the matrix allows to call it. <c>PolicyRole</c>, when
    /// lower, is the least role the route's policy lets through to the service, whose data-dependent rule
    /// refuses the rest with <c>RuleDetail</c>.
    /// </summary>
    private static readonly Endpoint[] Endpoints =
    [
        new("list Projects", HttpMethod.Get, Projects, "Viewer"),
        new("get a Project", HttpMethod.Get, $"{Projects}/default", "Viewer"),
        new(
            "create a Project",
            HttpMethod.Post,
            Projects,
            "Admin",
            new { key = "payments", name = "Payments" }
        ),
        new("list Environments", HttpMethod.Get, $"{Projects}/default/environments", "Viewer"),
        new(
            "create an Environment",
            HttpMethod.Post,
            $"{Projects}/default/environments",
            "Admin",
            new
            {
                key = "qa",
                name = "QA",
                isProduction = false,
            }
        ),
        new("list Flags", HttpMethod.Get, Flags, "Viewer"),
        new("get a Flag", HttpMethod.Get, Flag, "Viewer"),
        new("create a Flag", HttpMethod.Post, Flags, "Editor", FlagBody("checkout.other")),
        new("update a Flag", HttpMethod.Put, Flag, "Editor", new { name = "Renamed header" }),
        new(
            // A new config uses the first Variation, "off", in production too: swapping the values changes it.
            "change the value of a Variation production uses",
            HttpMethod.Put,
            Flag,
            "Admin",
            new
            {
                name = "New header",
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "true",
                    },
                    new
                    {
                        key = "on",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            },
            PolicyRole: "Editor",
            RuleDetail: ProductionVariationDetail
        ),
        new("archive a Flag", HttpMethod.Delete, Flag, "Admin"),
        new("get a config", HttpMethod.Get, $"{Flag}/environments/staging", "Viewer"),
        new(
            "change a config in a non-production Environment",
            HttpMethod.Put,
            $"{Flag}/environments/staging",
            "Editor",
            TurnOn
        ),
        new(
            "change a config in a production Environment",
            HttpMethod.Put,
            $"{Flag}/environments/production",
            "Admin",
            TurnOn,
            PolicyRole: "Editor",
            RuleDetail: ProductionConfigDetail
        ),
        new(
            "run Health Analysis",
            HttpMethod.Post,
            $"{Projects}/default/health-analysis",
            "Editor",
            new { }
        ),
        new("read the audit log", HttpMethod.Get, "/api/v1/audit", "Admin"),
    ];

    public PermissionMatrixTests(BanderasApiFactory factory)
        : base(factory) { }

    public static TheoryData<string, string> Cases()
    {
        TheoryData<string, string> cases = [];
        foreach (Endpoint endpoint in Endpoints)
        {
            foreach (string role in Roles)
            {
                cases.Add(endpoint.Name, role);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Endpoint_Role_GetsTheMatrixOutcomeAsync(string endpointName, string role)
    {
        Endpoint endpoint = Endpoints.Single(e => e.Name == endpointName);
        (
            await Client.PostAsJsonAsync(Flags, FlagBody(FlagKey), JsonOptions)
        ).EnsureSuccessStatusCode();
        using HttpClient client = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken(role));

        using HttpRequestMessage request = new(endpoint.Method, endpoint.Route);
        if (endpoint.Body is not null)
        {
            request.Content = JsonContent.Create(endpoint.Body, options: JsonOptions);
        }

        HttpResponseMessage response = await client.SendAsync(request);

        if (Allows(endpoint.LeastRole, role))
        {
            response.IsSuccessStatusCode.ShouldBeTrue(
                $"{role} → {endpoint.Name}: {(int)response.StatusCode} "
                    + await response.Content.ReadAsStringAsync()
            );
        }
        else
        {
            await AssertProblemBodyAsync(
                response,
                HttpStatusCode.Forbidden,
                "about:blank",
                "Forbidden",
                Allows(endpoint.PolicyRole ?? endpoint.LeastRole, role)
                    ? endpoint.RuleDetail
                        ?? throw new InvalidOperationException(
                            $"'{endpoint.Name}' has a PolicyRole but no RuleDetail."
                        )
                    : PolicyForbiddenDetail,
                endpoint.Route
            );
        }
    }

    private static bool Allows(string leastRole, string role) =>
        Array.IndexOf(Roles, role) >= Array.IndexOf(Roles, leastRole);

    private static object FlagBody(string key) =>
        new
        {
            key,
            name = "New header",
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

    private sealed record Endpoint(
        string Name,
        HttpMethod Method,
        string Route,
        string LeastRole,
        object? Body = null,
        string? PolicyRole = null,
        string? RuleDetail = null
    );
}
