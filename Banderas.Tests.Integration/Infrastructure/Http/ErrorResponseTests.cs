using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// The error responses the exception handling pipeline writes, each raised by a real endpoint (#130). Pinned
/// byte for byte while <c>GlobalExceptionMiddleware</c> became <c>UseExceptionHandler</c>, then converted to
/// field-by-field assertions on the raw JSON, which still fail on a renamed, missing or added member.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ErrorResponseTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string HealthRoute = "/api/v1/projects/default/health-analysis";

    public ErrorResponseTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task ValidationExceptionWithFieldErrors_Returns400ValidationProblemDetailsAsync()
    {
        await CreateFlagAsync(Client, "dark-mode");

        HttpResponseMessage response = await Client.PutAsync(
            $"{FlagsRoute}/dark-mode/environments/staging",
            Json(
                """{"isOn":true,"offVariation":"maybe","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}"""
            )
        );

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            title: "One or more validation errors occurred.",
            detail: "One or more validation errors occurred.",
            instance: $"{FlagsRoute}/dark-mode/environments/staging",
            "errors"
        );
        JsonElement errors = body.RootElement.GetProperty("errors");
        errors.EnumerateObject().Select(p => p.Name).ShouldBe(["OffVariation"]);
        errors
            .GetProperty("OffVariation")
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .GetString()
            .ShouldBe("The Off Variation 'maybe' isn't in the Flag's menu.");
    }

    // KI-013: a validator's 400 and the JSON parser's 400 have the same members as the service's above.
    [Fact]
    public async Task ManagementValidatorFailure_Returns400ValidationProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.PostAsync(
            FlagsRoute,
            Json(
                """{"key":"Not_A_Key","name":"x","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
            )
        );

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            title: "One or more validation errors occurred.",
            detail: "One or more validation errors occurred.",
            instance: FlagsRoute,
            "errors"
        );
        body.RootElement.GetProperty("errors")
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["Key"]);
    }

    [Fact]
    public async Task EvaluateValidatorFailure_Returns400ValidationProblemDetailsAsync()
    {
        await CreateFlagAsync(Client, "dark-mode");
        using HttpClient app = await CreateSdkKeyClientAsync("development");
        string route = "/api/v1/projects/default/environments/development/flags/dark-mode/evaluate";

        HttpResponseMessage response = await app.PostAsync(route, Json("""{"userId":" x "}"""));

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            title: "One or more validation errors occurred.",
            detail: "One or more validation errors occurred.",
            instance: route,
            "errors"
        );
        body.RootElement.GetProperty("errors")
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["UserId"]);
    }

    [Fact]
    public async Task JsonParserFailure_Returns400ValidationProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.PostAsync(
            FlagsRoute,
            Json(
                """{"key":"dark-mode","name":"x","salt":"abc","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
            )
        );

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            title: "One or more validation errors occurred.",
            detail: "One or more validation errors occurred.",
            instance: FlagsRoute,
            "errors"
        );
        body.RootElement.GetProperty("errors")
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldContain("$.salt");
    }

    // KI-011: errors the framework answers before an action runs get the house shape too, and no traceId.
    [Fact]
    public async Task BodyWithoutJsonContentType_Returns415ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.PostAsync(
            FlagsRoute,
            new StringContent("{}", Encoding.UTF8, "text/plain")
        );

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.UnsupportedMediaType,
            type: "about:blank",
            title: "Unsupported Media Type",
            detail: "Send the request body as JSON, with Content-Type: application/json.",
            instance: FlagsRoute
        );
    }

    [Fact]
    public async Task MethodTheRouteDoesNotAccept_Returns405ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.DeleteAsync(FlagsRoute);

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.MethodNotAllowed,
            type: "about:blank",
            title: "Method Not Allowed",
            detail: "This route doesn't accept DELETE.",
            instance: FlagsRoute
        );
        response.Content.Headers.Allow.ShouldBe(["GET", "POST"], ignoreOrder: true);
    }

    [Fact]
    public async Task UnknownRoute_Returns404ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.GetAsync("/api/v1/no-such-route");

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.NotFound,
            type: "about:blank",
            title: "Not Found",
            detail: "No route matches this path.",
            instance: "/api/v1/no-such-route"
        );
    }

    [Fact]
    public async Task ValidationExceptionWithoutFieldErrors_Returns400ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.GetAsync($"{FlagsRoute}/Not_A_Key");

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            type: "about:blank",
            title: "Bad Request",
            detail: "Flag Key must be 1\u2013100 lowercase letters, digits, dots, hyphens or underscores, "
                + "starting with a letter or digit.",
            instance: $"{FlagsRoute}/Not_A_Key"
        );
    }

    [Fact]
    public async Task DomainNotFound_Returns404ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.GetAsync($"{FlagsRoute}/no-such-flag");

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.NotFound,
            type: "about:blank",
            title: "Not Found",
            detail: "Project 'default' has no Flag with key 'no-such-flag'.",
            instance: $"{FlagsRoute}/no-such-flag"
        );
    }

    [Fact]
    public async Task DomainConflictWithExtensions_Returns409WithTheExtensionsAsync()
    {
        await CreateFlagAsync(Client, "dark-mode");
        (
            await Client.PutAsync(
                $"{FlagsRoute}/dark-mode/environments/staging",
                Json(
                    """{"isOn":false,"offVariation":"off","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}"""
                )
            )
        ).EnsureSuccessStatusCode();

        // Only staging serves "on", so the one use is the whole list.
        HttpResponseMessage response = await Client.PutAsync(
            $"{FlagsRoute}/dark-mode",
            Json(
                """{"name":"dark-mode","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
            )
        );

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.Conflict,
            type: "about:blank",
            title: "Conflict",
            detail: "Flag 'dark-mode' still uses the Variations this update removes: "
                + "'on' in staging rollout.fallthrough.variation. Change those configs first.",
            instance: $"{FlagsRoute}/dark-mode",
            "variationsInUse"
        );
        JsonElement use = body
            .RootElement.GetProperty("variationsInUse")
            .EnumerateArray()
            .ShouldHaveSingleItem();
        use.EnumerateObject().Select(p => p.Name).ShouldBe(["environment", "field", "variation"]);
        use.GetProperty("environment").GetString().ShouldBe("staging");
        use.GetProperty("field").GetString().ShouldBe("rollout.fallthrough.variation");
        use.GetProperty("variation").GetString().ShouldBe("on");
    }

    [Fact]
    public async Task UnknownException_Returns500WithNoInternalDetailsAsync()
    {
        // Health Analysis's 503 handler is registered: the fallback still runs after it declines.
        using HttpClient client = Factory.CreateClientWithThrowingAiFlagAnalyzer(
            exception: new InvalidOperationException("Secret internal detail.")
        );
        await CreateFlagAsync(client, "dark-mode");

        HttpResponseMessage response = await client.PostAsJsonAsync(HealthRoute, new { });

        using JsonDocument body = await AssertProblemBodyAsync(
            response,
            HttpStatusCode.InternalServerError,
            type: "about:blank",
            title: "An unexpected error occurred.",
            detail: "An internal error occurred. Please try again later.",
            instance: HealthRoute
        );
        body.RootElement.GetRawText().ShouldNotContain("Secret", Case.Insensitive);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task CreateFlagAsync(HttpClient client, string key) =>
        (
            await client.PostAsync(
                FlagsRoute,
                Json(
                    $$"""{"key":"{{key}}","name":"{{key}}","variations":[{"key":"off","kind":"Boolean","value":"false"},{"key":"on","kind":"Boolean","value":"true"}]}"""
                )
            )
        ).EnsureSuccessStatusCode();
}
