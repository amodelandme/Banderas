using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Auth;

/// <summary>
/// The evaluate route accepts an SDK Key for its own Environment and nothing else (#126): no key, an unknown
/// or revoked key and a person's JWT are 401, a key for another Environment or Project is 403. Also CORS: any
/// origin on evaluate, none on management routes.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class SdkKeyAuthenticationEndpointTests(BanderasApiFactory factory)
    : IntegrationTestBase(factory)
{
    private const string UnauthorizedDetail = "A valid bearer token is required.";
    private const string OtherEnvironmentDetail =
        "This SDK Key is for another Project or Environment.";

    // An unknown Flag Key: a 404 FlagNotFound comes from the controller, so the request got past authorization.
    private const string StagingEvaluate =
        "/api/v1/projects/default/environments/staging/flags/no-such-flag/evaluate";

    private static Task<HttpResponseMessage> EvaluateAsync(
        HttpClient client,
        string route = StagingEvaluate
    ) => client.PostAsJsonAsync(route, new { userId = "user-1" });

    [Theory]
    [InlineData("Server")]
    [InlineData("Client")]
    public async Task Evaluate_KeyForThisEnvironment_GetsThroughAsync(string kind)
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging", kind: kind);

        HttpResponseMessage response = await EvaluateAsync(client);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.GetProperty("errorCode").GetString().ShouldBe("FlagNotFound");
    }

    [Fact]
    public async Task Evaluate_NoKey_Returns401WithABearerChallengeAsync()
    {
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await EvaluateAsync(anonymous);

        await AssertUnauthorizedAsync(response);
        response.Headers.WwwAuthenticate.Select(h => h.ToString()).ShouldBe(["Bearer"]);
    }

    public static TheoryData<string, string> RefusedCredentials() =>
        new()
        {
            { "unknown Server Key", "bnd_srv_" + new string('A', 43) },
            { "unknown Client Key", "bnd_cli_" + new string('A', 43) },
            { "not a key", "not-a-key" },
            { "a person's JWT", TestAuthentication.CreateToken("Admin") },
        };

    [Theory]
    [MemberData(nameof(RefusedCredentials))]
    public async Task Evaluate_RefusedCredential_Returns401WithAnInvalidTokenChallengeAsync(
        string because,
        string token
    )
    {
        using HttpClient client = CreateAnonymousClient().WithToken(token);

        HttpResponseMessage response = await EvaluateAsync(client);

        await AssertUnauthorizedAsync(response);
        AuthenticationHeaderValue challenge = response.Headers.WwwAuthenticate.ShouldHaveSingleItem(
            because
        );
        challenge.ToString().ShouldBe("Bearer error=\"invalid_token\"", because);
    }

    [Fact]
    public async Task Evaluate_RevokedKey_Returns401OnTheNextRequestAsync()
    {
        string key = await CreateSdkKeyAsync("staging");
        using HttpClient client = CreateAnonymousClient().WithToken(key);
        (await EvaluateAsync(client)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (
            await Client.DeleteAsync(
                $"/api/v1/projects/default/environments/staging/keys/{await KeyIdAsync("staging")}"
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await AssertUnauthorizedAsync(await EvaluateAsync(client));
    }

    [Theory]
    [InlineData("default", "production")] // another Environment of the same Project
    [InlineData("default", "no-such-environment")] // one that doesn't exist: still 403, not 404
    [InlineData("payments", "staging")] // the same Environment key in another Project
    [InlineData("no-such-project", "staging")]
    [InlineData("Bad_Project", "staging")] // malformed: 403 before the action's 400 check
    [InlineData("default", "Bad_Env")]
    public async Task Evaluate_KeyForAnotherEnvironment_Returns403Async(
        string project,
        string environment
    )
    {
        (
            await Client.PostAsJsonAsync("/api/v1/projects", new { key = "payments", name = "Pay" })
        ).EnsureSuccessStatusCode();
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects/payments/environments",
                new
                {
                    key = "staging",
                    name = "Staging",
                    isProduction = false,
                }
            )
        ).EnsureSuccessStatusCode();
        using HttpClient client = await CreateSdkKeyClientAsync("staging");
        string route =
            $"/api/v1/projects/{project}/environments/{environment}/flags/no-such-flag/evaluate";

        HttpResponseMessage response = await EvaluateAsync(client, route);

        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Forbidden,
            "about:blank",
            "Forbidden",
            OtherEnvironmentDetail,
            route
        );
    }

    [Fact]
    public async Task ManagementRoute_SdkKey_Returns401Async()
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging");

        HttpResponseMessage response = await client.GetAsync("/api/v1/projects");

        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Unauthorized,
            "about:blank",
            "Unauthorized",
            UnauthorizedDetail,
            "/api/v1/projects"
        );
    }

    [Fact]
    public async Task Evaluate_RecordsLastUsedAt_AtMostOnceAMinuteAsync()
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging");
        (await LastUsedAtAsync()).ShouldBeNull();

        await EvaluateAsync(client);
        DateTime? first = await LastUsedAtAsync();
        await EvaluateAsync(client);
        DateTime? second = await LastUsedAtAsync();

        first.ShouldNotBeNull();
        first.Value.ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        second.ShouldBe(first);
    }

    [Fact]
    public async Task Evaluate_KeyRefusedWith403_DoesNotCountAsUseAsync()
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging");

        (
            await EvaluateAsync(
                client,
                "/api/v1/projects/default/environments/production/flags/no-such-flag/evaluate"
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await LastUsedAtAsync()).ShouldBeNull();
    }

    // ---------------------------------------------------------------- CORS

    [Fact]
    public async Task Evaluate_BrowserPreflight_AllowsAnyOriginWithoutCredentialsAsync()
    {
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await anonymous.SendAsync(
            Preflight(StagingEvaluate, "POST", "authorization,content-type")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["*"]);
        response.Headers.GetValues("Access-Control-Allow-Methods").ShouldBe(["POST"]);
        string allowed = response.Headers.GetValues("Access-Control-Allow-Headers").Single();
        allowed.ShouldContain("authorization", Case.Insensitive);
        allowed.ShouldContain("content-type", Case.Insensitive);
        response.Headers.Contains("Access-Control-Allow-Credentials").ShouldBeFalse();
    }

    [Fact]
    public async Task Evaluate_CrossOriginRequest_GetsAnAllowOriginHeaderAsync()
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging", kind: "Client");
        using HttpRequestMessage request = new(HttpMethod.Post, StagingEvaluate)
        {
            Content = JsonContent.Create(new { userId = "user-1" }),
        };
        request.Headers.Add("Origin", "https://shop.example.com");

        HttpResponseMessage response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["*"]);
    }

    [Theory]
    [InlineData("/api/v1/projects", "POST")]
    [InlineData("/api/v1/projects/default/flags", "GET")]
    [InlineData("/api/v1/projects/default/environments/staging/keys", "POST")]
    public async Task ManagementRoute_BrowserPreflight_GetsNoCorsHeadersAsync(
        string route,
        string method
    )
    {
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await anonymous.SendAsync(
            Preflight(route, method, "authorization")
        );

        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
        response.Headers.Contains("Access-Control-Allow-Methods").ShouldBeFalse();
    }

    private static HttpRequestMessage Preflight(string route, string method, string headers)
    {
        HttpRequestMessage request = new(HttpMethod.Options, route);
        request.Headers.Add("Origin", "https://shop.example.com");
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return request;
    }

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response) =>
        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Unauthorized,
            "about:blank",
            "Unauthorized",
            UnauthorizedDetail,
            StagingEvaluate
        );

    private async Task<JsonElement> OnlyKeyAsync(string environment)
    {
        HttpResponseMessage response = await Client.GetAsync(
            $"/api/v1/projects/default/environments/{environment}/keys"
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument body = await ReadRawJsonAsync(response);
        return body.RootElement.EnumerateArray().ShouldHaveSingleItem().Clone();
    }

    private async Task<string> KeyIdAsync(string environment) =>
        (await OnlyKeyAsync(environment)).GetProperty("id").GetString()!;

    private async Task<DateTime?> LastUsedAtAsync()
    {
        JsonElement lastUsedAt = (await OnlyKeyAsync("staging")).GetProperty("lastUsedAt");
        return lastUsedAt.ValueKind == JsonValueKind.Null ? null : lastUsedAt.GetDateTime();
    }
}
