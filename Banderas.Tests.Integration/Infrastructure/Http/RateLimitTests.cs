using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Api.Infrastructure.Http;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// Rate limits (#127): each partition answers 429 with <c>Retry-After</c> once its budget is spent, one caller's
/// exhaustion leaves the others alone, and the health probes are never limited. Each test starts its own host,
/// so its allowances start full, with a budget of <see cref="Budget"/> requests an hour in every category.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class RateLimitTests(BanderasApiFactory factory) : IntegrationTestBase(factory)
{
    private const int Budget = 2;

    /// <summary>The address every test request arrives from, unless it sends <see cref="PeerHeader"/>.</summary>
    private const string TrustedProxy = "10.0.0.1";

    /// <summary>A test-only header: the address the request arrives from, as the connection would report it.</summary>
    private const string PeerHeader = "X-Test-Peer";

    private const string TooManyRequestsDetail =
        "Too many requests. Retry after the number of seconds in the Retry-After header.";

    private const string ProjectsRoute = "/api/v1/projects";
    private const string HealthAnalysisRoute = "/api/v1/projects/default/health-analysis";

    // An unknown Flag Key: a 404 FlagNotFound means the request got past the limiter and authorization.
    private const string StagingEvaluate =
        "/api/v1/projects/default/environments/staging/flags/no-such-flag/evaluate";

    [Fact]
    public async Task Management_PastTheBudget_Returns429WithRetryAfter_AndOtherPeopleAreUnaffectedAsync()
    {
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        using HttpClient ada = CreateClient(host).WithToken(Token("ada"));
        using HttpClient grace = CreateClient(host).WithToken(Token("grace"));

        await SpendBudgetAsync(() => ada.GetAsync(ProjectsRoute), HttpStatusCode.OK);

        await AssertTooManyRequestsAsync(await ada.GetAsync(ProjectsRoute), ProjectsRoute);
        (await grace.GetAsync(ProjectsRoute)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HealthAnalysis_PastTheBudget_Returns429_AndLeavesManagementAndOtherPeopleAloneAsync()
    {
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        using HttpClient ada = CreateClient(host).WithToken(Token("ada"));
        using HttpClient grace = CreateClient(host).WithToken(Token("grace"));

        await SpendBudgetAsync(
            () => ada.PostAsJsonAsync(HealthAnalysisRoute, new { }),
            HttpStatusCode.OK
        );

        await AssertTooManyRequestsAsync(
            await ada.PostAsJsonAsync(HealthAnalysisRoute, new { }),
            HealthAnalysisRoute
        );
        // Health Analysis has its own allowance: Ada's management budget is untouched.
        (await ada.GetAsync(ProjectsRoute)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await grace.PostAsJsonAsync(HealthAnalysisRoute, new { })).StatusCode.ShouldBe(
            HttpStatusCode.OK
        );
    }

    [Theory]
    [InlineData("Server")]
    [InlineData("Client")]
    public async Task SdkKey_PastTheBudget_Returns429_AndAnotherKeyIsUnaffectedAsync(string kind)
    {
        // Created through the shared host, so creating them spends nothing in the limited one.
        string first = await CreateSdkKeyAsync("staging", kind: kind);
        string second = await CreateSdkKeyAsync("staging", kind: kind);
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        using HttpClient firstApp = CreateClient(host).WithToken(first);
        using HttpClient secondApp = CreateClient(host).WithToken(second);
        // As a browser calls evaluate: a script may read only the response headers CORS exposes.
        firstApp.DefaultRequestHeaders.Add("Origin", "https://app.example");

        await SpendBudgetAsync(() => EvaluateAsync(firstApp), HttpStatusCode.NotFound);

        HttpResponseMessage refused = await EvaluateAsync(firstApp);
        await AssertTooManyRequestsAsync(refused, StagingEvaluate);
        refused
            .Headers.GetValues("Access-Control-Expose-Headers")
            .ShouldContain(header => header.Contains("Retry-After"));
        (await EvaluateAsync(secondApp)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task NoValidCredential_PastTheBudget_Returns429_AndAnotherClientIpIsUnaffectedAsync()
    {
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        using HttpClient first = CreateClient(host, forwardedFor: "203.0.113.1");
        using HttpClient second = CreateClient(host, forwardedFor: "203.0.113.2");

        await SpendBudgetAsync(() => first.GetAsync(ProjectsRoute), HttpStatusCode.Unauthorized);

        // The same allowance whichever route or refused credential: the limit is on the client IP.
        await AssertTooManyRequestsAsync(await EvaluateAsync(first), StagingEvaluate);
        (await second.GetAsync(ProjectsRoute)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NoValidCredential_ForwardedForFromAnUnknownProxy_IsIgnoredAsync()
    {
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        HttpClient[] clients =
        [
            .. Enumerable
                .Range(1, Budget + 1)
                .Select(i => CreateClient(host, forwardedFor: $"203.0.113.{i}", peer: "10.0.0.9")),
        ];

        try
        {
            // Each claims a different client IP, but only a known proxy is believed: all share 10.0.0.9's allowance.
            foreach (HttpClient client in clients[..Budget])
            {
                (await client.GetAsync(ProjectsRoute)).StatusCode.ShouldBe(
                    HttpStatusCode.Unauthorized
                );
            }

            await AssertTooManyRequestsAsync(
                await clients[^1].GetAsync(ProjectsRoute),
                ProjectsRoute
            );
        }
        finally
        {
            foreach (HttpClient client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthProbes_AreNeverLimitedAsync(string probe)
    {
        using WebApplicationFactory<Program> host = CreateLimitedHost();
        using HttpClient anonymous = CreateClient(host);

        // Spend this client IP's budget first, so a limited probe would be refused.
        await SpendBudgetAsync(
            () => anonymous.GetAsync(ProjectsRoute),
            HttpStatusCode.Unauthorized
        );

        for (int i = 0; i < Budget * 3; i++)
        {
            (await anonymous.GetAsync(probe)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private static string Token(string userId) =>
        TestAuthentication.CreateToken("Admin", userId: userId);

    private static Task<HttpResponseMessage> EvaluateAsync(HttpClient client) =>
        client.PostAsJsonAsync(StagingEvaluate, new { userId = "user-1" });

    private static async Task SpendBudgetAsync(
        Func<Task<HttpResponseMessage>> send,
        HttpStatusCode expected
    )
    {
        for (int i = 0; i < Budget; i++)
        {
            HttpResponseMessage response = await send();
            response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task AssertTooManyRequestsAsync(
        HttpResponseMessage response,
        string instance
    )
    {
        using JsonDocument _ = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.TooManyRequests,
            type: "about:blank",
            title: "Too Many Requests",
            detail: TooManyRequestsDetail,
            instance: instance
        );

        // The allowance refills once an hour: never longer than that to wait, and never "now".
        TimeSpan? retryAfter = response.Headers.RetryAfter?.Delta;
        retryAfter.ShouldNotBeNull("a 429 must say when to retry");
        retryAfter.Value.ShouldBeInRange(TimeSpan.FromSeconds(1), TimeSpan.FromHours(1));
    }

    /// <summary>
    /// A host of its own, so its allowances start full: each caller may send <see cref="Budget"/> requests an
    /// hour in every category, and <see cref="TrustedProxy"/> is the one known proxy.
    /// </summary>
    private WebApplicationFactory<Program> CreateLimitedHost() =>
        Factory.WithWebHostBuilder(builder =>
        {
            // In-memory, not UseSetting: added after the shared host's own budgets, so these win.
            Dictionary<string, string?> settings = new()
            {
                ["ForwardedHeaders:KnownProxies:0"] = TrustedProxy,
            };
            foreach (string category in Enum.GetNames<RateLimitCategory>())
            {
                settings[$"RateLimits:{category}:TokenLimit"] = $"{Budget}";
                settings[$"RateLimits:{category}:TokensPerPeriod"] = $"{Budget}";
                settings[$"RateLimits:{category}:ReplenishmentPeriod"] = "01:00:00";
            }

            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter, PeerAddressStartupFilter>()
            );
        });

    private static HttpClient CreateClient(
        WebApplicationFactory<Program> host,
        string? forwardedFor = null,
        string peer = TrustedProxy
    )
    {
        HttpClient client = host.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );
        client.DefaultRequestHeaders.Add(PeerHeader, peer);
        if (forwardedFor is not null)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        }

        return client;
    }

    /// <summary>
    /// The test server reports no remote address. This sets it from <see cref="PeerHeader"/>, ahead of the app's
    /// own pipeline, as a real connection from that address would.
    /// </summary>
    private sealed class PeerAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(
                    (context, nextMiddleware) =>
                    {
                        if (
                            context.Request.Headers.TryGetValue(PeerHeader, out StringValues peer)
                            && IPAddress.TryParse(peer, out IPAddress? address)
                        )
                        {
                            context.Connection.RemoteIpAddress = address;
                        }

                        return nextMiddleware(context);
                    }
                );
                next(app);
            };
    }
}
