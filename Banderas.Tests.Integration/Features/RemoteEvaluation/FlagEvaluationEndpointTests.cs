using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Banderas.Api.Features.RemoteEvaluation;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Evaluation;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Banderas.Tests.Integration.Features.RemoteEvaluation;

/// <summary>
/// Evaluation on <c>/api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate</c> (#91):
/// every Reason through HTTP, the 404 and 400 cases, and the per-Environment edge cases.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagEvaluationEndpointTests : IntegrationTestBase
{
    private const string ProjectRoute = "/api/v1/projects/default";
    private const string FlagsRoute = $"{ProjectRoute}/flags";
    private const string FlagKey = "checkout.new-header";

    public FlagEvaluationEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    private static string EvaluateRoute(
        string environment = "staging",
        string key = FlagKey,
        string project = "default"
    ) => $"/api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate";

    private async Task CreateFlagAsync(string key = FlagKey, string project = "default") =>
        (
            await Client.PostAsJsonAsync(
                $"/api/v1/projects/{project}/flags",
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
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

    private async Task ConfigureAsync(
        string rollout,
        bool isOn = true,
        string environment = "staging",
        string key = FlagKey
    ) =>
        (
            await Client.PutAsync(
                $"{FlagsRoute}/{key}/environments/{environment}",
                new StringContent(
                    $$"""{"isOn":{{(isOn ? "true" : "false")}},"offVariation":"off","rollout":{{rollout}}}""",
                    Encoding.UTF8,
                    "application/json"
                )
            )
        ).EnsureSuccessStatusCode();

    /// <summary>One client per Project and Environment the test evaluates in, each with a Server Key for it.</summary>
    private readonly Dictionary<string, HttpClient> _sdkClients = [];

    private async Task<HttpResponseMessage> EvaluateAsync(string body, string? route = null)
    {
        route ??= EvaluateRoute();
        HttpClient client = await SdkClientForAsync(route);
        return await client.PostAsync(
            route,
            new StringContent(body, Encoding.UTF8, "application/json")
        );
    }

    /// <summary>A client with an SDK Key for the route's Project and Environment, made on first use.</summary>
    private async Task<HttpClient> SdkClientForAsync(string route)
    {
        // /api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate
        string[] segments = route.Split('/');
        string scope = $"{segments[4]}/{segments[6]}";
        if (!_sdkClients.TryGetValue(scope, out HttpClient? client))
        {
            client = await CreateSdkKeyClientAsync(segments[6], segments[4]);
            _sdkClients[scope] = client;
        }

        return client;
    }

    private async Task<JsonDocument> EvaluateOkAsync(string body, string? route = null)
    {
        HttpResponseMessage response = await EvaluateAsync(body, route);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadRawJsonAsync(response);
    }

    // ---------------------------------------------------------------- Reasons

    [Fact]
    public async Task Evaluate_FallthroughVariation_ServesItWithReasonDefaultAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync("""{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""");

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        JsonElement detail = body.RootElement;
        detail.GetProperty("flagKey").GetString().ShouldBe(FlagKey);
        detail.GetProperty("variationKey").GetString().ShouldBe("on");
        detail.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.True);
        detail.GetProperty("reason").GetString().ShouldBe("Default");
        detail.GetProperty("errorCode").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Evaluate_FlagOff_ServesTheOffVariationWithReasonDisabledAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""",
            isOn: false
        );

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        body.RootElement.GetProperty("variationKey").GetString().ShouldBe("off");
        body.RootElement.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.False);
        body.RootElement.GetProperty("reason").GetString().ShouldBe("Disabled");
    }

    [Theory]
    [InlineData(100, "on", JsonValueKind.True)]
    [InlineData(0, "off", JsonValueKind.False)]
    public async Task Evaluate_FallthroughSplit_GivesReasonSplitAsync(
        int onWeight,
        string expectedVariation,
        JsonValueKind expectedValue
    )
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            $$$"""{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":{{{onWeight}}}},{"variation":"off","weight":{{{100 - onWeight}}}}]}}"""
        );

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        body.RootElement.GetProperty("variationKey").GetString().ShouldBe(expectedVariation);
        body.RootElement.GetProperty("value").ValueKind.ShouldBe(expectedValue);
        body.RootElement.GetProperty("reason").GetString().ShouldBe("Split");
    }

    [Fact]
    public async Task Evaluate_RolesRule_MatchingRole_GivesReasonTargetingMatchAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );

        using JsonDocument body = await EvaluateOkAsync(
            """{"userId":"user-1","roles":["staff","BETA"]}"""
        );

        body.RootElement.GetProperty("variationKey").GetString().ShouldBe("on");
        body.RootElement.GetProperty("reason").GetString().ShouldBe("TargetingMatch");
        body.RootElement.GetProperty("ruleIndex").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Evaluate_RolesRule_NoMatchingRole_GivesReasonDefaultAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        body.RootElement.GetProperty("variationKey").GetString().ShouldBe("off");
        body.RootElement.GetProperty("reason").GetString().ShouldBe("Default");
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"userId":""}""")]
    [InlineData("""{"userId":null,"roles":[]}""")]
    public async Task Evaluate_SplitWithoutUserId_Gives200WithTargetingKeyMissingAsync(
        string request
    )
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}}"""
        );

        using JsonDocument body = await EvaluateOkAsync(request);

        AssertError(body.RootElement, "TargetingKeyMissing");
    }

    [Theory]
    [InlineData("""{"type":"gradual","variation":"on"}""")]
    // A type #160 removed, left behind unconverted: it fails closed rather than being guessed at.
    [InlineData("""{"type":"everyone","variation":"on"}""")]
    public async Task Evaluate_StoredRolloutTheEngineRejects_Gives200WithParseErrorAsync(
        string rollout
    )
    {
        await CreateFlagAsync();
        await OverwriteStagingRolloutAsync(rollout);

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        AssertError(body.RootElement, "ParseError");
        body.RootElement.GetProperty("errorMessage").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Evaluate_MissingConfig_FailsClosedWith200AndParseErrorAsync()
    {
        await CreateFlagAsync();
        using (IServiceScope scope = Factory.Services.CreateScope())
        {
            BanderasDbContext db = scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
            int deleted = await db.Database.ExecuteSqlAsync(
                $"""
                DELETE FROM environment_configs WHERE "EnvironmentId" = (
                    SELECT e."Id" FROM environments e JOIN projects p ON p."Id" = e."ProjectId"
                    WHERE p."Key" = 'default' AND e."Key" = 'staging')
                """
            );
            deleted.ShouldBe(1);
        }

        using JsonDocument body = await EvaluateOkAsync("""{"userId":"user-1"}""");

        AssertError(body.RootElement, "ParseError");
    }

    // ---------------------------------------------------------------- Values

    [Theory]
    [InlineData("Number", "42.5", JsonValueKind.Number)]
    [InlineData("String", "\"blue\"", JsonValueKind.String)]
    [InlineData("Json", """{"color":"blue","sizes":[1,2]}""", JsonValueKind.Object)]
    [InlineData("Json", """[1,"two",{"three":3}]""", JsonValueKind.Array)]
    public async Task Evaluate_ReturnsTheValueAsRealJsonAsync(
        string kind,
        string value,
        JsonValueKind expectedKind
    )
    {
        (
            await Client.PostAsJsonAsync(
                FlagsRoute,
                new
                {
                    key = "typed.flag",
                    name = "Typed",
                    variations = new[]
                    {
                        new
                        {
                            key = "only",
                            kind,
                            value,
                        },
                    },
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

        using JsonDocument body = await EvaluateOkAsync("{}", EvaluateRoute(key: "typed.flag"));

        JsonElement served = body.RootElement.GetProperty("value");
        served.ValueKind.ShouldBe(expectedKind);
        using JsonDocument expected = JsonDocument.Parse(value);
        JsonElement.DeepEquals(served, expected.RootElement).ShouldBeTrue(served.GetRawText());
    }

    // ---------------------------------------------------------------- 404

    [Fact]
    public async Task Evaluate_UnknownFlagKey_Gives404WithErrorCodeFlagNotFoundAsync()
    {
        HttpResponseMessage response = await EvaluateAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute(key: "no.such-flag")
        );

        await AssertFlagNotFoundAsync(response);
    }

    [Fact]
    public async Task Evaluate_ArchivedFlag_Gives404WithErrorCodeFlagNotFoundAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync("""{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""");
        (await Client.DeleteAsync($"{FlagsRoute}/{FlagKey}")).EnsureSuccessStatusCode();

        HttpResponseMessage response = await EvaluateAsync("""{"userId":"user-1"}""");

        await AssertFlagNotFoundAsync(response);
    }

    // ---------------------------------------------------------------- 400

    [Theory]
    [InlineData("""{"userId":" user-1"}""", "UserId")]
    [InlineData("""{"userId":"user-1 "}""", "UserId")]
    [InlineData("""{"userId":"user\u0001-1"}""", "UserId")]
    [InlineData("""{"userId":"   "}""", "UserId")]
    [InlineData("""{"userId":"user-1","roles":["beta "]}""", "Roles[0]")]
    [InlineData("""{"userId":"user-1","roles":["ok","\tbeta"]}""", "Roles[1]")]
    [InlineData("""{"userId":"user-1","roles":[""]}""", "Roles[0]")]
    public async Task Evaluate_InputThatCleaningWouldChange_Gives400Async(
        string request,
        string field
    )
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await EvaluateAsync(request);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey(field);
    }

    [Fact]
    public async Task Evaluate_UserIdTooLong_Gives400Async()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await EvaluateAsync(
            $$"""{"userId":"{{new string('u', 257)}}"}"""
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey("UserId");
    }

    [Fact]
    public async Task Evaluate_TooManyRoles_Gives400Async()
    {
        await CreateFlagAsync();
        string roles = string.Join(",", Enumerable.Range(0, 51).Select(i => $"\"r{i}\""));

        HttpResponseMessage response = await EvaluateAsync(
            $$"""{"userId":"user-1","roles":[{{roles}}]}"""
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey("Roles");
    }

    private static string Attributes(string members) => $"{{\"attributes\":{{{members}}}}}";

    public static TheoryData<string, string, string> InvalidAttributes() =>
        new()
        {
            {
                "too many Attributes",
                Attributes(string.Join(",", Enumerable.Range(0, 51).Select(i => $"\"a{i}\":1"))),
                "Attributes"
            },
            { "a name starting with a digit", """{"attributes":{"9lives":1}}""", "Attributes" },
            { "a name with a space", """{"attributes":{"home country":"NL"}}""", "Attributes" },
            { "a name ending in a newline", """{"attributes":{"country\n":"NL"}}""", "Attributes" },
            { "an empty name", """{"attributes":{"":"NL"}}""", "Attributes" },
            {
                "a name over 100 characters",
                Attributes($"\"{new string('a', 101)}\":1"),
                "Attributes"
            },
            { "a null value", """{"attributes":{"country":null}}""", "Attributes.country" },
            { "an array value", """{"attributes":{"country":["NL"]}}""", "Attributes.country" },
            {
                "an object value",
                """{"attributes":{"country":{"code":"NL"}}}""",
                "Attributes.country"
            },
            {
                "a number too large for a decimal",
                """{"attributes":{"seats":1e30}}""",
                "Attributes.seats"
            },
            {
                "a number with more digits than a decimal holds",
                """{"attributes":{"seats":50.00000000000000000000000000001}}""",
                "Attributes.seats"
            },
            {
                "a number a decimal would round to 0",
                """{"attributes":{"seats":1e-30}}""",
                "Attributes.seats"
            },
            {
                "a string over 256 characters",
                Attributes($"\"email\":\"{new string('e', 257)}\""),
                "Attributes.email"
            },
            {
                "a string with a trailing space",
                """{"attributes":{"country":"NL "}}""",
                "Attributes.country"
            },
            {
                "a string with a control character",
                """{"attributes":{"country":"N\u0001L"}}""",
                "Attributes.country"
            },
            {
                "userId as an Attribute",
                """{"attributes":{"userId":"u-1"}}""",
                "Attributes.userId"
            },
            { "roles as an Attribute", """{"attributes":{"roles":"staff"}}""", "Attributes.roles" },
        };

    [Theory]
    [MemberData(nameof(InvalidAttributes))]
    public async Task Evaluate_InvalidAttributes_Gives400AtTheAttributeAsync(
        string description,
        string request,
        string field
    )
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await EvaluateAsync(request);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe([field], description);
    }

    [Fact]
    public async Task Evaluate_ReservedAttributeName_PointsToTheTopLevelFieldAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await EvaluateAsync("""{"attributes":{"userId":"u-1"}}""");

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem
            .Errors["Attributes.userId"]
            .ShouldBe([
                "'userId' isn't an Attribute here: send it as the top-level 'userId' field.",
            ]);
    }

    [Theory]
    [InlineData("""{"userId":"user-1","attributes":{"seats":79228162514264337593543950335}}""")]
    [InlineData("""{"userId":"user-1","attributes":{"seats":-0.5,"plan":"pro","isBeta":false}}""")]
    [InlineData("""{"userId":"user-1","attributes":{"_a.b-c":"\u00e9"}}""")]
    public async Task Evaluate_ValidAttributes_Gives200Async(string request)
    {
        await CreateFlagAsync();
        await ConfigureAsync("""{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""");

        using JsonDocument body = await EvaluateOkAsync(request);

        body.RootElement.GetProperty("variationKey").GetString().ShouldBe("on");
    }

    [Theory]
    [InlineData("""{"userId":"user-1"}""")]
    [InlineData("""{"userId":"user-1","attributes":null}""")]
    [InlineData("""{"userId":"user-1","attributes":{}}""")]
    public async Task Evaluate_WithoutAttributes_BehavesAsBeforeAsync(string request)
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}}"""
        );
        using JsonDocument baseline = await EvaluateOkAsync("""{"userId":"user-1"}""");

        using JsonDocument body = await EvaluateOkAsync(request);

        JsonElement.DeepEquals(body.RootElement, baseline.RootElement).ShouldBeTrue();
    }

    [Fact]
    public async Task Evaluate_DefaultValueField_Gives400Async()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await EvaluateAsync(
            """{"userId":"user-1","defaultValue":true}"""
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey("$.defaultValue");
    }

    [Fact]
    public async Task Evaluate_MalformedFlagKey_Gives400Async()
    {
        // A malformed Project or Environment key can't be the SDK Key's: that is a 403 before the action runs
        // (SdkKeyAuthenticationEndpointTests), as is an unknown one.
        HttpResponseMessage response = await EvaluateAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute(key: "Bad:Key")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertProblemContentType(response);
    }

    // ---------------------------------------------------------------- Per-Environment edge cases

    [Fact]
    public async Task Evaluate_SameFlagConfiguredDifferentlyPerEnvironment_ServesEachConfigAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""",
            environment: "staging"
        );
        await ConfigureAsync(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}""",
            environment: "production"
        );

        using JsonDocument development = await EvaluateOkAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute("development")
        );
        using JsonDocument staging = await EvaluateOkAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute("staging")
        );
        using JsonDocument production = await EvaluateOkAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute("production")
        );

        development.RootElement.GetProperty("reason").GetString().ShouldBe("Disabled");
        development.RootElement.GetProperty("variationKey").GetString().ShouldBe("off");
        staging.RootElement.GetProperty("reason").GetString().ShouldBe("Default");
        staging.RootElement.GetProperty("variationKey").GetString().ShouldBe("on");
        production.RootElement.GetProperty("reason").GetString().ShouldBe("Default");
        production.RootElement.GetProperty("variationKey").GetString().ShouldBe("off");
    }

    [Fact]
    public async Task Evaluate_SameUser_GetsTheSameBucketInEveryEnvironmentAsync()
    {
        string[] environments = ["development", "staging", "production"];
        const string Rollout =
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}}""";
        await CreateFlagAsync();
        foreach (string environment in environments)
        {
            await ConfigureAsync(Rollout, environment: environment);
        }

        var servedByUser = new Dictionary<string, string>();
        for (int i = 0; i < 40; i++)
        {
            string userId = $"user-{i}";
            var served = new List<string>();
            foreach (string environment in environments)
            {
                using JsonDocument body = await EvaluateOkAsync(
                    $$"""{"userId":"{{userId}}"}""",
                    EvaluateRoute(environment)
                );
                served.Add(body.RootElement.GetProperty("variationKey").GetString()!);
            }

            served
                .Distinct()
                .ShouldHaveSingleItem($"{userId} was served {string.Join(", ", served)}");
            servedByUser[userId] = served[0];
        }

        // At 50% with a random salt, 40 users all landing on one side has odds of about 1 in 5 × 10^11.
        servedByUser.Values.Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Evaluate_NewEnvironment_ServesTheFirstVariationAsync()
    {
        await CreateFlagAsync();
        (
            await Client.PostAsJsonAsync(
                $"{ProjectRoute}/environments",
                new
                {
                    key = "production-eu",
                    name = "Production EU",
                    isProduction = true,
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

        using JsonDocument body = await EvaluateOkAsync(
            """{"userId":"user-1"}""",
            EvaluateRoute("production-eu")
        );

        body.RootElement.GetProperty("reason").GetString().ShouldBe("Disabled");
        body.RootElement.GetProperty("variationKey").GetString().ShouldBe("off");
        body.RootElement.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.False);
    }

    // ---------------------------------------------------------------- Logs and telemetry

    [Fact]
    public async Task Evaluate_RecordsTheOutcome_AndNeverTheRawUserIdAsync()
    {
        const string UserId = "alice@example.com";
        var logs = new RecordingLoggerProvider();
        var telemetry = new RecordingTelemetryService();
        HttpClient client = await ClientRecordingAsync(logs, telemetry);
        await CreateFlagAsync();
        await ConfigureAsync(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );

        (
            await client.PostAsync(
                EvaluateRoute(),
                new StringContent(
                    $$"""{"userId":"{{UserId}}","roles":["beta"]}""",
                    Encoding.UTF8,
                    "application/json"
                )
            )
        ).StatusCode.ShouldBe(HttpStatusCode.OK);

        (string project, string environment, EvaluationDetail detail) =
            telemetry.FlagEvaluations.ShouldHaveSingleItem();
        project.ShouldBe("default");
        environment.ShouldBe("staging");
        detail.FlagKey.ShouldBe(FlagKey);
        detail.Reason.ShouldBe(EvaluationReason.TargetingMatch);
        detail.VariationKey.ShouldBe("on");
        detail.ErrorCode.ShouldBeNull();
        (LogLevel level, string entry, _) = logs.EntryContaining("Flag evaluation complete");
        level.ShouldBe(LogLevel.Information);
        entry.ShouldContain($"Flag={FlagKey}", Case.Sensitive);
        entry.ShouldContain("Environment=staging", Case.Sensitive);
        entry.ShouldContain("Reason=TargetingMatch", Case.Sensitive);
        entry.ShouldContain("Variation=on", Case.Sensitive);
        // The first 8 lowercase hex characters of SHA-256 over the UTF-8 user ID.
        string fingerprint = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(UserId)))[..8]
            .ToLowerInvariant();
        entry.ShouldContain($"UserId={fingerprint} ", Case.Sensitive);
        logs.Entries.ShouldAllBe(e => !e.Message.Contains(UserId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Evaluate_ReasonError_LogsAWarningAsync()
    {
        var logs = new RecordingLoggerProvider();
        HttpClient client = await ClientRecordingAsync(logs, new RecordingTelemetryService());
        await CreateFlagAsync();
        await OverwriteStagingRolloutAsync("""{"type":"gradual","variation":"on"}""");

        (
            await client.PostAsync(
                EvaluateRoute(),
                new StringContent("""{"userId":"user-1"}""", Encoding.UTF8, "application/json")
            )
        ).StatusCode.ShouldBe(HttpStatusCode.OK);

        (LogLevel level, string entry, _) = logs.EntryContaining("Flag evaluation complete");
        level.ShouldBe(LogLevel.Warning);
        entry.ShouldContain("Reason=Error", Case.Sensitive);
        entry.ShouldContain("ErrorCode=ParseError", Case.Sensitive);
    }

    /// <summary>A client with a staging SDK Key, on a host that records logs and telemetry.</summary>
    private async Task<HttpClient> ClientRecordingAsync(
        RecordingLoggerProvider logs,
        RecordingTelemetryService telemetry
    ) =>
        Factory
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<ITelemetryService>();
                    services.AddSingleton<ITelemetryService>(telemetry);
                    services.AddSingleton<ILoggerProvider>(logs);
                })
            )
            .CreateClient()
            .WithToken(await CreateSdkKeyAsync("staging"));

    // ---------------------------------------------------------------- Helpers

    private static void AssertError(JsonElement detail, string errorCode)
    {
        detail.GetProperty("flagKey").GetString().ShouldBe(FlagKey);
        detail.GetProperty("reason").GetString().ShouldBe("Error");
        detail.GetProperty("errorCode").GetString().ShouldBe(errorCode);
        detail.GetProperty("variationKey").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private async Task AssertFlagNotFoundAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.GetProperty("errorCode").GetString().ShouldBe("FlagNotFound");
    }

    /// <summary>
    /// Turns the Flag on in staging with a rollout the write-time validator would refuse, to reach the engine's ParseError: data that
    /// got past validation, for example from an older version.
    /// </summary>
    private async Task OverwriteStagingRolloutAsync(string rollout)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        BanderasDbContext db = scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
        int updated = await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE environment_configs SET "IsOn" = true, "Rollout" = CAST({rollout} AS jsonb)
            WHERE "EnvironmentId" = (
                SELECT e."Id" FROM environments e JOIN projects p ON p."Id" = e."ProjectId"
                WHERE p."Key" = 'default' AND e."Key" = 'staging')
            """
        );
        updated.ShouldBe(1);
    }
}
