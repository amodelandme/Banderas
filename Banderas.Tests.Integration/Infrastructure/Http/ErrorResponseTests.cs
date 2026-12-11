using System.Net;
using System.Net.Http.Json;
using System.Text;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// The error responses the exception handling pipeline writes, each raised by a real endpoint (#130). The
/// bodies are pinned byte for byte, so moving the mapping from one mechanism to another cannot change them.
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
                """{"isOn":true,"offVariation":"maybe","rollout":{"type":"everyone","variation":"on"}}"""
            )
        );

        await AssertBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            """
            {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"detail":"One or more validation errors occurred.","instance":"/api/v1/projects/default/flags/dark-mode/environments/staging","errors":{"OffVariation":["The Off Variation \u0027maybe\u0027 isn\u0027t in the Flag\u0027s menu."]}}
            """
        );
    }

    [Fact]
    public async Task ValidationExceptionWithoutFieldErrors_Returns400ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.GetAsync($"{FlagsRoute}/Not_A_Key");

        await AssertBodyAsync(
            response,
            HttpStatusCode.BadRequest,
            """
            {"type":"about:blank","title":"Bad Request","status":400,"detail":"Flag Key must be 1\u2013100 lowercase letters, digits, dots, hyphens or underscores, starting with a letter or digit.","instance":"/api/v1/projects/default/flags/Not_A_Key"}
            """
        );
    }

    [Fact]
    public async Task DomainNotFound_Returns404ProblemDetailsAsync()
    {
        HttpResponseMessage response = await Client.GetAsync($"{FlagsRoute}/no-such-flag");

        await AssertBodyAsync(
            response,
            HttpStatusCode.NotFound,
            """
            {"type":"about:blank","title":"Not Found","status":404,"detail":"Project \u0027default\u0027 has no Flag with key \u0027no-such-flag\u0027.","instance":"/api/v1/projects/default/flags/no-such-flag"}
            """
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
                    """{"isOn":false,"offVariation":"off","rollout":{"type":"everyone","variation":"on"}}"""
                )
            )
        ).EnsureSuccessStatusCode();

        // Only staging serves "on". One use keeps the body's order fixed: the uses of several configs come
        // in the order the database returns the configs.
        HttpResponseMessage response = await Client.PutAsync(
            $"{FlagsRoute}/dark-mode",
            Json(
                """{"name":"dark-mode","variations":[{"key":"off","kind":"Boolean","value":"false"}]}"""
            )
        );

        await AssertBodyAsync(
            response,
            HttpStatusCode.Conflict,
            """
            {"type":"about:blank","title":"Conflict","status":409,"detail":"Flag \u0027dark-mode\u0027 still uses the Variations this update removes: \u0027on\u0027 in staging rollout.variation. Change those configs first.","instance":"/api/v1/projects/default/flags/dark-mode","variationsInUse":[{"environment":"staging","field":"rollout.variation","variation":"on"}]}
            """
        );
    }

    [Fact]
    public async Task UnknownException_Returns500WithNoInternalDetailsAsync()
    {
        using HttpClient client = Factory.CreateClientWithThrowingAiFlagAnalyzer(
            exception: new InvalidOperationException("Secret internal detail.")
        );
        await CreateFlagAsync(client, "dark-mode");

        HttpResponseMessage response = await client.PostAsJsonAsync(HealthRoute, new { });

        await AssertBodyAsync(
            response,
            HttpStatusCode.InternalServerError,
            """
            {"type":"about:blank","title":"An unexpected error occurred.","status":500,"detail":"An internal error occurred. Please try again later.","instance":"/api/v1/projects/default/health-analysis"}
            """
        );
    }

    [Fact]
    public async Task UnknownException_IsLoggedOnceAtErrorAsync()
    {
        RecordingLoggerProvider logs = new();
        InvalidOperationException thrown = new("Secret internal detail.");
        using HttpClient client = Factory.CreateClientWithThrowingAiFlagAnalyzer(logs, thrown);
        await CreateFlagAsync(client, "dark-mode");

        await client.PostAsJsonAsync(HealthRoute, new { });

        LogEntry entry = logs.Entries.Where(e => e.Level >= LogLevel.Error).ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Message.ShouldBe($"Unhandled exception on POST {HealthRoute}");
        entry.Exception.ShouldBeSameAs(thrown);
    }

    private static async Task AssertBodyAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string body
    )
    {
        response.StatusCode.ShouldBe(status);
        AssertProblemContentType(response);
        (await response.Content.ReadAsStringAsync()).ShouldBe(body);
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
