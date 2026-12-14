using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.RemoteEvaluation;

/// <summary>
/// Pins the Evaluation Detail JSON wire shape with raw <see cref="JsonDocument"/> parsing: exact field
/// names, field order, JSON types, and no extra fields (#91).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagEvaluationContractTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string EvaluateRoute =
        "/api/v1/projects/default/environments/staging/flags/contract.flag/evaluate";

    private static readonly string[] DetailFields =
    [
        "flagKey",
        "variationKey",
        "value",
        "reason",
        "errorCode",
        "errorMessage",
        "ruleIndex",
    ];

    public FlagEvaluationContractTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task EvaluationDetail_Served_ShapeAsync()
    {
        // The Fallthrough decides, so ruleIndex is present and null: EvaluationDetail_RuleMatch covers a number.
        await CreateContractFlagAsync(
            """{"type":"rules","rules":[],"fallthrough":{"variation":"treatment"}}"""
        );

        using JsonDocument body = await EvaluateAsync("""{"userId":"u-1","roles":["beta"]}""");

        JsonElement detail = body.RootElement;
        detail.EnumerateObject().Select(p => p.Name).ShouldBe(DetailFields);
        detail.GetProperty("flagKey").GetString().ShouldBe("contract.flag");
        detail.GetProperty("variationKey").GetString().ShouldBe("treatment");
        detail.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.String);
        detail.GetProperty("value").GetString().ShouldBe("green");
        detail.GetProperty("reason").GetString().ShouldBe("Default");
        detail.GetProperty("errorCode").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("errorMessage").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task EvaluationDetail_RuleMatch_HasANumericRuleIndexAsync()
    {
        await CreateContractFlagAsync(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["u-9"]}],"serve":{"variation":"control"}},{"conditions":[{"attribute":"userId","operator":"in","values":["u-1"]}],"serve":{"variation":"treatment"}}],"fallthrough":{"variation":"control"}}"""
        );

        using JsonDocument body = await EvaluateAsync("""{"userId":"u-1"}""");

        JsonElement detail = body.RootElement;
        detail.EnumerateObject().Select(p => p.Name).ShouldBe(DetailFields);
        detail.GetProperty("reason").GetString().ShouldBe("TargetingMatch");
        detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Number);
        detail.GetProperty("ruleIndex").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task EvaluationDetail_Error_ShapeAsync()
    {
        await CreateContractFlagAsync(
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"treatment","weight":50},{"variation":"control","weight":50}]}}"""
        );

        using JsonDocument body = await EvaluateAsync("{}");

        JsonElement detail = body.RootElement;
        detail.EnumerateObject().Select(p => p.Name).ShouldBe(DetailFields);
        detail.GetProperty("flagKey").GetString().ShouldBe("contract.flag");
        detail.GetProperty("variationKey").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("value").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("reason").GetString().ShouldBe("Error");
        detail.GetProperty("errorCode").GetString().ShouldBe("TargetingKeyMissing");
        detail.GetProperty("errorMessage").ValueKind.ShouldBe(JsonValueKind.String);
        detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task FlagNotFound_ProblemDetails_ShapeAsync()
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging");
        HttpResponseMessage response = await client.PostAsync(
            EvaluateRoute,
            new StringContent("""{"userId":"u-1"}""", Encoding.UTF8, "application/json")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        AssertProblemContentType(response);
        using JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement problem = body.RootElement;
        problem
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(
                ["type", "title", "status", "detail", "instance", "errorCode"],
                ignoreOrder: true
            );
        problem.GetProperty("status").GetInt32().ShouldBe(404);
        problem.GetProperty("errorCode").GetString().ShouldBe("FlagNotFound");
    }

    private async Task CreateContractFlagAsync(string rollout)
    {
        (
            await Client.PostAsJsonAsync(
                FlagsRoute,
                new
                {
                    key = "contract.flag",
                    name = "Contract Flag",
                    variations = new[]
                    {
                        new
                        {
                            key = "control",
                            kind = "String",
                            value = "\"blue\"",
                        },
                        new
                        {
                            key = "treatment",
                            kind = "String",
                            value = "\"green\"",
                        },
                    },
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

        (
            await Client.PutAsync(
                $"{FlagsRoute}/contract.flag/environments/staging",
                new StringContent(
                    $$"""{"isOn":true,"offVariation":"control","rollout":{{rollout}}}""",
                    Encoding.UTF8,
                    "application/json"
                )
            )
        ).EnsureSuccessStatusCode();
    }

    private async Task<JsonDocument> EvaluateAsync(string request)
    {
        using HttpClient client = await CreateSdkKeyClientAsync("staging");
        HttpResponseMessage response = await client.PostAsync(
            EvaluateRoute,
            new StringContent(request, Encoding.UTF8, "application/json")
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadRawJsonAsync(response);
    }
}
