using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Api.Features.Audit;
using Banderas.Api.Shared;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// <c>rules</c> rollouts over HTTP (#157): a config saves and evaluates with its Reason and Rule index; every
/// write-side limit and structural rule gives a 400 at its field path; the production rule, the Variation-value
/// rule (#148) and the menu-edit 409 (#118) cover Rule serves and Split entries (#158); the audit log records
/// the whole document.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class RulesRolloutEndpointTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string FlagKey = "checkout.button";
    private const string FlagRoute = $"{FlagsRoute}/{FlagKey}";

    /// <summary>The menu: <c>control</c> is the first Variation, so new configs serve it.</summary>
    private const string Menu = """
        [{"key":"control","kind":"String","value":"\"grey\""},
         {"key":"treatment","kind":"String","value":"\"blue\""},
         {"key":"vip","kind":"String","value":"\"gold\""}]
        """;

    /// <summary>QA users get <c>vip</c> (Rule 0), staff get <c>treatment</c> (Rule 1), everyone else <c>control</c>.</summary>
    private const string QaThenStaff = """
        {"type":"rules","rules":[
          {"conditions":[{"attribute":"userId","operator":"in","values":["qa-1","qa-2"]}],"serve":{"variation":"vip"}},
          {"conditions":[{"attribute":"roles","operator":"in","values":["staff"]}],"serve":{"variation":"treatment"}}
        ],"fallthrough":{"variation":"control"}}
        """;

    public RulesRolloutEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    // ---------------------------------------------------------------- Save and evaluate

    [Fact]
    public async Task PutConfig_Rules_SavesTheDocumentAsWrittenAsync()
    {
        await CreateFlagAsync();

        (await PutConfigAsync("staging", QaThenStaff)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagRoute}/environments/staging")
        );
        ShouldBeJson(body.RootElement.GetProperty("rollout"), QaThenStaff);
    }

    [Theory]
    [InlineData("""{"userId":"qa-2","roles":["staff"]}""", "vip", "TargetingMatch", 0)]
    [InlineData("""{"userId":"u-1","roles":["Staff"]}""", "treatment", "TargetingMatch", 1)]
    [InlineData("""{"userId":"u-1","roles":["viewer"]}""", "control", "Default", null)]
    [InlineData("""{}""", "control", "Default", null)]
    public async Task Evaluate_Rules_GivesTheReasonAndRuleIndexAsync(
        string context,
        string variation,
        string reason,
        int? ruleIndex
    )
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", QaThenStaff)).EnsureSuccessStatusCode();
        using HttpClient sdk = await CreateSdkKeyClientAsync("staging");

        HttpResponseMessage response = await sdk.PostAsync(
            $"/api/v1/projects/default/environments/staging/flags/{FlagKey}/evaluate",
            new StringContent(context, Encoding.UTF8, "application/json")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement detail = body.RootElement;
        detail.GetProperty("variationKey").GetString().ShouldBe(variation);
        detail.GetProperty("reason").GetString().ShouldBe(reason);
        if (ruleIndex is null)
        {
            detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        else
        {
            detail.GetProperty("ruleIndex").GetInt32().ShouldBe(ruleIndex.Value);
        }
    }

    /// <summary>
    /// QA users get <c>vip</c> (Rule 0); staff get a Split in which <c>treatment</c> has every Bucket (Rule 1);
    /// everyone else a Fallthrough Split in which <c>control</c> has every Bucket. The weights of 0 and 100 make
    /// the result independent of the Flag's random salt; the golden vectors pin the thresholds.
    /// </summary>
    private static readonly string QaThenStaffSplit =
        $$"""{"type":"rules","rules":[{{Rule(Condition("qa-1"))}},{{Rule(
            """{"attribute":"roles","operator":"in","values":["staff"]}""",
            Split(("vip", "0"), ("treatment", "100"))
        )}}],"fallthrough":{{Split(("treatment", "0"), ("control", "100"))}}}""";

    [Theory]
    [InlineData("""{"userId":"qa-1","roles":["staff"]}""", "vip", "TargetingMatch", 0)]
    [InlineData("""{"userId":"u-1","roles":["staff"]}""", "treatment", "Split", 1)]
    [InlineData("""{"userId":"u-1"}""", "control", "Split", null)]
    public async Task Evaluate_Splits_GiveReasonSplitAndTheRuleIndexAsync(
        string context,
        string variation,
        string reason,
        int? ruleIndex
    )
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", QaThenStaffSplit)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        using HttpClient sdk = await CreateSdkKeyClientAsync("staging");

        JsonElement detail = await EvaluateAsync(sdk, context);

        detail.GetProperty("variationKey").GetString().ShouldBe(variation);
        detail.GetProperty("reason").GetString().ShouldBe(reason);
        if (ruleIndex is null)
        {
            detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        else
        {
            detail.GetProperty("ruleIndex").GetInt32().ShouldBe(ruleIndex.Value);
        }
    }

    [Fact]
    public async Task Evaluate_ReachingASplitWithoutAUserId_GivesTargetingKeyMissingAsync()
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", QaThenStaffSplit)).EnsureSuccessStatusCode();
        using HttpClient sdk = await CreateSdkKeyClientAsync("staging");

        JsonElement detail = await EvaluateAsync(sdk, """{"roles":["staff"]}""");

        detail.GetProperty("reason").GetString().ShouldBe("Error");
        detail.GetProperty("errorCode").GetString().ShouldBe("TargetingKeyMissing");
        detail.GetProperty("variationKey").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    /// <summary>Dutch accounts with 50 seats or more get <c>vip</c>; Acme staff get <c>treatment</c>.</summary>
    private const string ByAttributes = """
        {"type":"rules","rules":[
          {"conditions":[{"attribute":"country","operator":"in","values":["NL"]},
                         {"attribute":"seats","operator":"greaterThanOrEqual","values":[50]}],"serve":{"variation":"vip"}},
          {"conditions":[{"attribute":"email","operator":"endsWith","values":["@acme.com"]},
                         {"attribute":"isBeta","operator":"in","values":[true]}],"serve":{"variation":"treatment"}}
        ],"fallthrough":{"variation":"control"}}
        """;

    [Theory]
    [InlineData("""{"attributes":{"country":"NL","seats":50.00}}""", "vip", "TargetingMatch", 0)]
    [InlineData("""{"attributes":{"country":"nl","seats":50}}""", "control", "Default", null)]
    [InlineData("""{"attributes":{"country":"NL","seats":"50"}}""", "control", "Default", null)]
    [InlineData(
        """{"attributes":{"email":"a@acme.com","isBeta":true}}""",
        "treatment",
        "TargetingMatch",
        1
    )]
    [InlineData("""{"attributes":{"email":"a@acme.com"}}""", "control", "Default", null)]
    [InlineData("""{"userId":"u-1"}""", "control", "Default", null)]
    public async Task Evaluate_RulesOnAttributes_GivesTheReasonAndRuleIndexAsync(
        string context,
        string variation,
        string reason,
        int? ruleIndex
    )
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", ByAttributes)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        using HttpClient sdk = await CreateSdkKeyClientAsync("staging");

        JsonElement detail = await EvaluateAsync(sdk, context);

        detail.GetProperty("variationKey").GetString().ShouldBe(variation);
        detail.GetProperty("reason").GetString().ShouldBe(reason);
        if (ruleIndex is null)
        {
            detail.GetProperty("ruleIndex").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        else
        {
            detail.GetProperty("ruleIndex").GetInt32().ShouldBe(ruleIndex.Value);
        }
    }

    [Fact]
    public async Task PutConfig_RulesOnAttributes_SavesTheTypedValuesAsWrittenAsync()
    {
        await CreateFlagAsync();

        (await PutConfigAsync("staging", ByAttributes)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagRoute}/environments/staging")
        );
        ShouldBeJson(body.RootElement.GetProperty("rollout"), ByAttributes);
    }

    [Fact]
    public async Task PutConfig_Split_SavesTheDocumentAsWrittenAsync()
    {
        await CreateFlagAsync();

        (await PutConfigAsync("staging", QaThenStaffSplit)).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagRoute}/environments/staging")
        );
        ShouldBeJson(body.RootElement.GetProperty("rollout"), QaThenStaffSplit);
    }

    // ---------------------------------------------------------------- 400 at the field's path

    public static TheoryData<string, string, string> InvalidRollouts() =>
        new()
        {
            {
                "too many Rules",
                Rules(Repeat(Limits.MaxRules + 1, Rule(Condition("u-1")))),
                "Rollout.rules"
            },
            {
                "too many Conditions",
                Rules(
                    Rule(
                        string.Join(
                            ",",
                            Enumerable.Repeat(Condition("u-1"), Limits.MaxConditions + 1)
                        )
                    )
                ),
                "Rollout.rules[0].conditions"
            },
            {
                "too many values",
                Rules(
                    Rule(
                        Condition([
                            .. Enumerable.Range(0, Limits.MaxValues + 1).Select(i => $"u-{i}"),
                        ])
                    )
                ),
                "Rollout.rules[0].conditions[0].values"
            },
            {
                "a value too long",
                Rules(Rule(Condition("u-1", new string('u', Limits.MaxValueLength + 1)))),
                "Rollout.rules[0].conditions[0].values[1]"
            },
            {
                "a document over 32 KB",
                Rules(Repeat(40, Rule(Condition([.. Enumerable.Repeat(new string('u', 250), 4)])))),
                "Rollout"
            },
            {
                "an empty value list",
                Rules(Rule(Condition([]))),
                "Rollout.rules[0].conditions[0].values"
            },
            { "an empty Condition list", Rules(Rule("")), "Rollout.rules[0].conditions" },
            {
                "an unknown field in a Condition",
                Rules(Rule("""{"attribute":"userId","operator":"in","values":["a"],"x":1}""")),
                "Rollout.rules[0].conditions[0].x"
            },
            {
                "an unknown operator",
                Rules(Rule("""{"attribute":"userId","operator":"matches","values":["a"]}""")),
                "Rollout.rules[0].conditions[0].operator"
            },
            {
                "a string operator on roles",
                Rules(Rule("""{"attribute":"roles","operator":"startsWith","values":["sta"]}""")),
                "Rollout.rules[0].conditions[0].operator"
            },
            {
                "mixed value types",
                Rules(Rule("""{"attribute":"country","operator":"in","values":["NL",5]}""")),
                "Rollout.rules[0].conditions[0].values"
            },
            {
                "an empty string value",
                Rules(Rule("""{"attribute":"email","operator":"endsWith","values":[""]}""")),
                "Rollout.rules[0].conditions[0].values[0]"
            },
            {
                "two values for greaterThan",
                Rules(Rule("""{"attribute":"seats","operator":"greaterThan","values":[1,2]}""")),
                "Rollout.rules[0].conditions[0].values"
            },
            {
                "a string for greaterThan",
                Rules(Rule("""{"attribute":"seats","operator":"greaterThan","values":["1"]}""")),
                "Rollout.rules[0].conditions[0].values[0]"
            },
            {
                "an Attribute name starting with a digit",
                Rules(Rule("""{"attribute":"9lives","operator":"in","values":["a"]}""")),
                "Rollout.rules[0].conditions[0].attribute"
            },
            {
                "an Attribute name with a space",
                Rules(Rule("""{"attribute":"home country","operator":"in","values":["a"]}""")),
                "Rollout.rules[0].conditions[0].attribute"
            },
            {
                "an Attribute name ending in a newline",
                Rules(Rule("""{"attribute":"country\n","operator":"in","values":["a"]}""")),
                "Rollout.rules[0].conditions[0].attribute"
            },
            {
                "an Attribute name over 100 characters",
                Rules(
                    Rule(
                        $$"""{"attribute":"{{new string(
                            'a',
                            Limits.MaxAttributeNameLength + 1
                        )}}","operator":"in","values":["a"]}"""
                    )
                ),
                "Rollout.rules[0].conditions[0].attribute"
            },
            {
                "an empty Attribute name",
                Rules(Rule("""{"attribute":"","operator":"in","values":["a"]}""")),
                "Rollout.rules[0].conditions[0].attribute"
            },
            {
                "a string Attribute value too long",
                Rules(
                    Rule(
                        $$"""{"attribute":"email","operator":"contains","values":["{{new string(
                            'e',
                            Limits.MaxValueLength + 1
                        )}}"]}"""
                    )
                ),
                "Rollout.rules[0].conditions[0].values[0]"
            },
            {
                "Split weights adding up to 99.99",
                FallthroughSplit(("control", "50"), ("treatment", "49.99")),
                "Rollout.fallthrough.split"
            },
            {
                "a Split weight with three decimal places",
                FallthroughSplit(("control", "50.005"), ("treatment", "50")),
                "Rollout.fallthrough.split[0].weight"
            },
            {
                "a Split naming a Variation twice",
                FallthroughSplit(("control", "50"), ("control", "50")),
                "Rollout.fallthrough.split[1].variation"
            },
            {
                "a Split with one entry",
                FallthroughSplit(("control", "100")),
                "Rollout.fallthrough.split"
            },
            {
                "a Split in a Rule serving a Variation not in the menu",
                Rules(Rule(Condition("u-1"), Split(("control", "50"), ("maybe", "50")))),
                "Rollout.rules[0].serve.split[1].variation"
            },
            {
                "a serve with both a Variation and a Split",
                """{"type":"rules","rules":[],"fallthrough":{"variation":"control","split":[{"variation":"control","weight":50},{"variation":"vip","weight":50}]}}""",
                "Rollout.fallthrough"
            },
            {
                "a Rule serving a Variation not in the menu",
                Rules(Rule(Condition("u-1"), serve: "maybe")),
                "Rollout.rules[0].serve.variation"
            },
        };

    [Theory]
    [MemberData(nameof(InvalidRollouts))]
    public async Task PutConfig_InvalidRules_Returns400AtTheFieldPathAndChangesNothingAsync(
        string description,
        string rollout,
        string field
    )
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync("staging", rollout);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe([field], description);
        (await ReadAuditActionsAsync()).ShouldBe(["flag.created"]);
    }

    [Fact]
    public async Task PutConfig_RulesAtEveryLimit_IsAcceptedAsync()
    {
        await CreateFlagAsync();
        string full = Condition([
            new string('u', Limits.MaxValueLength),
            .. Enumerable.Range(0, Limits.MaxValues - 1).Select(i => $"{i}"),
        ]);
        string small = Condition("u-1");
        string rollout = Rules(
            Rule(string.Join(",", [full, .. Enumerable.Repeat(small, Limits.MaxConditions - 1)])),
            Repeat(Limits.MaxRules - 1, Rule(small))
        );

        (await PutConfigAsync("staging", rollout)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---------------------------------------------------------------- Production rules and menu edits

    [Fact]
    public async Task PutConfig_EditorChangesAProductionConfigWithRules_Returns403Async()
    {
        await CreateFlagAsync();
        using HttpClient editor = EditorClient();

        HttpResponseMessage response = await editor.PutAsync(
            $"{FlagRoute}/environments/production",
            Body(ConfigJson(QaThenStaff))
        );

        await ReadProblemDetailsAsync(response, HttpStatusCode.Forbidden);
        (await ReadAuditActionsAsync()).ShouldBe(["flag.created"]);
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesTheValueOfAVariationAProductionRuleServes_Returns403Async()
    {
        // Only Rule 0 serves "vip" in production: the Off Variation and Fallthrough are "control".
        await CreateFlagAsync();
        (await PutConfigAsync("production", QaThenStaff)).EnsureSuccessStatusCode();
        using HttpClient editor = EditorClient();

        HttpResponseMessage response = await editor.PutAsync(
            FlagRoute,
            Body(
                $$"""{"name":"Button","variations":{{Menu.Replace("\\\"gold\\\"", "\\\"platinum\\\"", StringComparison.Ordinal)}}}"""
            )
        );

        ProblemDetails problem = await ReadProblemDetailsAsync(response, HttpStatusCode.Forbidden);
        problem.Detail.ShouldNotBeNull().ShouldEndWith("'vip' in 'production'.", Case.Sensitive);
    }

    [Fact]
    public async Task UpdateFlag_RemovingAVariationARuleServes_Returns409NamingTheRulePathAsync()
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", QaThenStaff)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await Client.PutAsync(
            FlagRoute,
            Body(
                """{"name":"Button","variations":[{"key":"control","kind":"String","value":"\"grey\""},{"key":"vip","kind":"String","value":"\"gold\""}]}"""
            )
        );

        await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("variationsInUse")
            .EnumerateArray()
            .Select(use =>
                $"{use.GetProperty("environment").GetString()} {use.GetProperty("field").GetString()} {use.GetProperty("variation").GetString()}"
            )
            .ShouldBe(["staging rollout.rules[1].serve.variation treatment"]);
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesTheValueOfAVariationAProductionSplitServes_Returns403Async()
    {
        // Only a Split entry serves "vip" in production, and with weight 0: it is still served by the config.
        await CreateFlagAsync();
        (
            await PutConfigAsync(
                "production",
                $$"""{"type":"rules","rules":[],"fallthrough":{{Split(("control", "100"), ("vip", "0"))}}}"""
            )
        ).EnsureSuccessStatusCode();
        using HttpClient editor = EditorClient();

        HttpResponseMessage response = await editor.PutAsync(
            FlagRoute,
            Body(
                $$"""{"name":"Button","variations":{{Menu.Replace("\\\"gold\\\"", "\\\"platinum\\\"", StringComparison.Ordinal)}}}"""
            )
        );

        ProblemDetails problem = await ReadProblemDetailsAsync(response, HttpStatusCode.Forbidden);
        problem.Detail.ShouldNotBeNull().ShouldEndWith("'vip' in 'production'.", Case.Sensitive);
    }

    [Fact]
    public async Task UpdateFlag_RemovingAVariationASplitServes_Returns409NamingTheSplitPathsAsync()
    {
        await CreateFlagAsync();
        (await PutConfigAsync("staging", QaThenStaffSplit)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await Client.PutAsync(
            FlagRoute,
            Body(
                """{"name":"Button","variations":[{"key":"control","kind":"String","value":"\"grey\""},{"key":"vip","kind":"String","value":"\"gold\""}]}"""
            )
        );

        await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("variationsInUse")
            .EnumerateArray()
            .Select(use =>
                $"{use.GetProperty("environment").GetString()} {use.GetProperty("field").GetString()} {use.GetProperty("variation").GetString()}"
            )
            .ShouldBe([
                "staging rollout.rules[1].serve.split[1].variation treatment",
                "staging rollout.fallthrough.split[0].variation treatment",
            ]);
    }

    // ---------------------------------------------------------------- Audit

    [Fact]
    public async Task PutConfig_Rules_AddsOneAuditEntryWithTheWholeRolloutBeforeAndAfterAsync()
    {
        await CreateFlagAsync();

        (await PutConfigAsync("staging", QaThenStaff)).EnsureSuccessStatusCode();

        AuditEntryResponse entry = (await ReadAuditAsync())[0];
        entry.Action.ShouldBe("flag.config.updated");
        entry.Environment.ShouldBe("staging");
        ShouldBeJson(
            entry.Changes.GetProperty("rollout"),
            $$$"""{"before":{"type":"rules","rules":[],"fallthrough":{"variation":"control"}},"after":{{{QaThenStaff}}}}"""
        );
    }

    [Fact]
    public async Task PutConfig_ReorderingTwoRules_IsRecordedAsAChangeAsync()
    {
        await CreateFlagAsync();
        string staffThenQa = Rules(
            Rule("""{"attribute":"roles","operator":"in","values":["staff"]}""", "treatment"),
            Rule("""{"attribute":"userId","operator":"in","values":["qa-1","qa-2"]}""", "vip")
        );
        (await PutConfigAsync("staging", QaThenStaff)).EnsureSuccessStatusCode();

        (await PutConfigAsync("staging", staffThenQa)).EnsureSuccessStatusCode();

        IReadOnlyList<AuditEntryResponse> entries = await ReadAuditAsync();
        entries
            .Select(e => e.Action)
            .ShouldBe(["flag.config.updated", "flag.config.updated", "flag.created"]);
        ShouldBeJson(
            entries[0].Changes.GetProperty("rollout"),
            $$"""{"before":{{QaThenStaff}},"after":{{staffThenQa}}}"""
        );
    }

    // ---------------------------------------------------------------- Helpers

    /// <summary>The write-side limits, read from the API's constants.</summary>
    private static class Limits
    {
        public const int MaxRules = EnvironmentConfigRules.MaxRules;
        public const int MaxConditions = EnvironmentConfigRules.MaxConditionsPerRule;
        public const int MaxValues = EnvironmentConfigRules.MaxValuesPerCondition;
        public const int MaxValueLength = EnvironmentConfigRules.MaxConditionValueLength;
        public const int MaxAttributeNameLength = AttributeNameRules.MaxLength;
    }

    private static string Rules(params string[] rules) =>
        $$$"""{"type":"rules","rules":[{{{string.Join(",", rules.Where(r => r.Length > 0))}}}],"fallthrough":{"variation":"control"}}""";

    private static string Rule(string conditions, string serve = "vip") =>
        $$$"""{"conditions":[{{{conditions}}}],"serve":{{{(serve.StartsWith('{') ? serve : $$"""{"variation":"{{serve}}"}""")}}}}""";

    /// <summary>A serve that splits across <paramref name="entries"/> (weights as JSON numbers).</summary>
    private static string Split(params (string Variation, string Weight)[] entries) =>
        $$"""{"split":[{{string.Join(
            ",",
            entries.Select(e => $$"""{"variation":"{{e.Variation}}","weight":{{e.Weight}}}""")
        )}}]}""";

    private static string FallthroughSplit(params (string Variation, string Weight)[] entries) =>
        $$"""{"type":"rules","rules":[],"fallthrough":{{Split(entries)}}}""";

    private static string Condition(params string[] userIds) =>
        $$"""{"attribute":"userId","operator":"in","values":{{JsonSerializer.Serialize(userIds)}}}""";

    private static string Repeat(int count, string rule) =>
        string.Join(",", Enumerable.Repeat(rule, count));

    private static string ConfigJson(string rollout) =>
        $$"""{"isOn":true,"offVariation":"control","rollout":{{rollout}}}""";

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private Task<HttpResponseMessage> PutConfigAsync(string environment, string rollout) =>
        Client.PutAsync($"{FlagRoute}/environments/{environment}", Body(ConfigJson(rollout)));

    private static async Task<JsonElement> EvaluateAsync(HttpClient sdk, string context)
    {
        HttpResponseMessage response = await sdk.PostAsync(
            $"/api/v1/projects/default/environments/staging/flags/{FlagKey}/evaluate",
            new StringContent(context, Encoding.UTF8, "application/json")
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.Clone();
    }

    private HttpClient EditorClient() =>
        CreateAnonymousClient().WithToken(TestAuthentication.CreateToken("Editor"));

    private async Task CreateFlagAsync() =>
        (
            await Client.PostAsync(
                FlagsRoute,
                Body($$"""{"key":"{{FlagKey}}","name":"Button","variations":{{Menu}}}""")
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Created);

    /// <summary>Reads the whole log, newest first.</summary>
    private async Task<IReadOnlyList<AuditEntryResponse>> ReadAuditAsync()
    {
        AuditPageResponse? page = await Client.GetFromJsonAsync<AuditPageResponse>(
            "/api/v1/audit?limit=200",
            JsonOptions
        );
        return page.ShouldNotBeNull().Entries;
    }

    private async Task<IReadOnlyList<string>> ReadAuditActionsAsync() =>
        [.. (await ReadAuditAsync()).Select(e => e.Action).Reverse()];

    /// <summary>Compares JSON ignoring formatting and member order; array order counts.</summary>
    private static void ShouldBeJson(JsonElement actual, string expected)
    {
        using JsonDocument expectedDocument = JsonDocument.Parse(expected);
        JsonElement
            .DeepEquals(actual, expectedDocument.RootElement)
            .ShouldBeTrue($"expected {expected.Trim()}, got {actual.GetRawText()}");
    }
}
