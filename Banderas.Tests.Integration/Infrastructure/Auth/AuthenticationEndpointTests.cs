using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Auth;

/// <summary>
/// People's JWTs on the management routes, the anonymous health probes, and the evaluate route that stays
/// anonymous until SDK Keys replace it (#122, ticket 1/6).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AuthenticationEndpointTests(BanderasApiFactory factory)
    : IntegrationTestBase(factory)
{
    private const string ProjectsRoute = "/api/v1/projects";
    private const string UnauthorizedDetail = "A valid bearer token is required.";
    private const string ForbiddenDetail = "You don't have permission to do this.";

    public static TheoryData<string, string> RejectedTokens() =>
        new()
        {
            {
                "expired",
                TestAuthentication.CreateToken("Admin", expires: DateTime.UtcNow.AddHours(-1))
            },
            {
                "wrong issuer",
                TestAuthentication.CreateToken("Admin", issuer: "https://login.attacker.test/")
            },
            {
                "wrong audience",
                TestAuthentication.CreateToken("Admin", audience: "api://another-app")
            },
            {
                "unknown signing key",
                TestAuthentication.CreateToken(
                    "Admin",
                    signingKey: new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32))
                )
            },
            { "not a JWT", "not-a-token" },
        };

    [Fact]
    public async Task ManagementRoute_NoToken_Returns401WithABearerChallengeAsync()
    {
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await anonymous.GetAsync(ProjectsRoute);

        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Unauthorized,
            "about:blank",
            "Unauthorized",
            UnauthorizedDetail,
            ProjectsRoute
        );
        response.Headers.WwwAuthenticate.Select(h => h.ToString()).ShouldBe(["Bearer"]);
    }

    [Theory]
    [MemberData(nameof(RejectedTokens))]
    public async Task ManagementRoute_InvalidToken_Returns401WithAnInvalidTokenChallengeAsync(
        string because,
        string token
    )
    {
        using HttpClient client = CreateAnonymousClient().WithToken(token);

        HttpResponseMessage response = await client.GetAsync(ProjectsRoute);

        // The detail stays generic: why the token failed goes only in the header (RFC 6750).
        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Unauthorized,
            "about:blank",
            "Unauthorized",
            UnauthorizedDetail,
            ProjectsRoute
        );
        AuthenticationHeaderValue challenge = response.Headers.WwwAuthenticate.ShouldHaveSingleItem(
            because
        );
        challenge.Scheme.ShouldBe("Bearer", because);
        challenge.Parameter.ShouldNotBeNull(because);
        challenge.Parameter.ShouldStartWith("error=\"invalid_token\"", Case.Sensitive, because);
    }

    [Theory]
    [InlineData("Viewer")]
    [InlineData("Editor")]
    [InlineData("Admin")]
    public async Task ManagementRoute_AnyRole_CanReadAsync(string role)
    {
        using HttpClient client = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken(role));

        HttpResponseMessage response = await client.GetAsync($"{ProjectsRoute}/default/flags");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Owner", TestAuthentication.UserId)] // not a Banderas role
    [InlineData("admin", TestAuthentication.UserId)] // role names are exact
    [InlineData(null, TestAuthentication.UserId)]
    [InlineData("Admin", null)] // no user ID claim
    public async Task ManagementRoute_ValidTokenWithoutRoleOrUserId_Returns403Async(
        string? role,
        string? userId
    )
    {
        using HttpClient client = CreateAnonymousClient()
            .WithToken(TestAuthentication.CreateToken(role, userId));

        HttpResponseMessage response = await client.GetAsync(ProjectsRoute);

        // The shape #124's ForbiddenException must match: same members, title and type.
        await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Forbidden,
            "about:blank",
            "Forbidden",
            ForbiddenDetail,
            ProjectsRoute
        );
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthProbe_NoToken_ReportsHealthyStatusOnlyAsync(string route)
    {
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await anonymous.GetAsync(route);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    [Fact]
    public async Task HealthProbes_DatabaseUnreachable_ReadyFailsAndLiveStaysUpAsync()
    {
        using HttpClient anonymous = Factory
            .WithUnreachableDatabase()
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        HttpResponseMessage live = await anonymous.GetAsync("/health/live");
        HttpResponseMessage ready = await anonymous.GetAsync("/health/ready");

        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        ready.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await ready.Content.ReadAsStringAsync()).ShouldBe("Unhealthy");
    }

    [Fact]
    public async Task EvaluateRoute_NoToken_StillEvaluatesUntilSdkKeysAsync()
    {
        // Anonymous on purpose until ticket 4/6 puts the SdkKey scheme on this route.
        using HttpClient anonymous = CreateAnonymousClient();

        HttpResponseMessage response = await anonymous.PostAsJsonAsync(
            "/api/v1/projects/default/environments/development/flags/no-such-flag/evaluate",
            new { userId = "user-1" }
        );

        // 404 FlagNotFound comes from the controller, so the request got past authorization.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        AssertProblemContentType(response);
    }
}
