using System.Text.Json;
using Banderas.Api.Features.HealthAnalysis;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Features.HealthAnalysis;

/// <summary>
/// What the AI health analysis is given for a Project's Flags, and that every operator-written field went
/// through the prompt sanitizer first. HTTP can't observe either.
/// </summary>
[Trait("Category", "Unit")]
public sealed class FlagHealthInputBuilderTests
{
    private static readonly IPromptSanitizer Marking = new MarkingPromptSanitizer();

    private readonly Project _project = new("shop", "Shop");
    private readonly Environment _development;
    private readonly Environment _production;

    public FlagHealthInputBuilderTests()
    {
        _development = new Environment(_project, "development", "Development", false);
        _production = new Environment(_project, "production", "Production", true);
    }

    private IReadOnlyList<Environment> Environments => [_development, _production];

    [Fact]
    public void Build_SanitizesEveryOperatorWrittenField()
    {
        FlagDefinition flag = NewFlag(
            "checkout.new-header",
            "New header",
            description: "Controls the header",
            tags: ["squad-checkout"]
        );
        flag.Configure(
            _production,
            isOn: true,
            offVariation: "off",
            rollout: """
            {"type": "rules",
             "rules": [{"conditions": [{"attribute": "plan", "operator": "in", "values": ["beta"]}],
                        "serve": {"variation": "on"}}],
             "fallthrough": {"split": [{"variation": "on", "weight": 10}, {"variation": "off", "weight": 90}]}}
            """
        );

        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [flag], Marking)
            .ShouldHaveSingleItem();

        sent.Key.ShouldBe("S[checkout.new-header]");
        sent.Name.ShouldBe("S[New header]");
        sent.Description.ShouldBe("S[Controls the header]");
        sent.Tags.ShouldBe(["S[squad-checkout]"]);
        sent.Variations.ShouldBe([
            new VariationResponse("S[off]", "Boolean", "false"),
            new VariationResponse("S[on]", "Boolean", "true"),
        ]);
        EnvironmentConfigHealthInput production = sent.Environments[1];
        production.Environment.ShouldBe("S[production]");
        production.IsOn.ShouldBeTrue();
        production.OffVariation.ShouldBe("S[off]");
        // The Attribute name and every Variation key are sanitized; the operator comes from a closed list.
        production.Rollout.ShouldBe(
            new RolloutSummary(
                true,
                [new RuleSummary(0, [new("S[plan]", "in", 1)], new("S[on]", null))],
                new ServeSummary(null, [new("S[on]", 10m), new("S[off]", 90m)])
            ),
            RolloutSummaryComparer.Instance
        );
    }

    [Fact]
    public void Build_SendsTheConfigInEveryEnvironmentInEnvironmentOrder()
    {
        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [NewFlag("dark-mode", "Dark mode")], Marking)
            .ShouldHaveSingleItem();

        sent.Environments.Select(e => e.Environment).ShouldBe(["S[development]", "S[production]"]);
        sent.Environments.ShouldAllBe(e => !e.IsOn);
    }

    [Fact]
    public void Build_WhenAFlagHasNoConfigInAnEnvironment_ThrowsInsteadOfLeavingItOut()
    {
        // Corrupted data (configs are eager): the AI must not be told the Environment doesn't exist.
        Environment staging = new(_project, "staging", "Staging", false);

        Should.Throw<InvalidOperationException>(() =>
            FlagHealthInputBuilder.Build(
                [_development, staging, _production],
                [NewFlag("dark-mode", "Dark mode")],
                Marking
            )
        );
    }

    [Fact]
    public void Build_NullDescription_StaysNull()
    {
        FlagHealthInputBuilder
            .Build(Environments, [NewFlag("dark-mode", "Dark mode", description: null)], Marking)
            .ShouldHaveSingleItem()
            .Description.ShouldBeNull();
    }

    [Fact]
    public void Build_JsonVariationValue_SanitizesItsStringsAndStaysJson()
    {
        FlagDefinition flag = new(
            _project,
            "theme",
            "Theme",
            [
                new Variation("plain", VariationKind.Json, """{"color":"white","sizes":[1,2]}"""),
                new Variation("dark", VariationKind.Json, """{"color":"black","sizes":[3]}"""),
            ],
            [_development, _production]
        );

        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [flag], Marking)
            .ShouldHaveSingleItem();

        sent.Variations[0].Value.ShouldBe("""{"S[color]":"S[white]","S[sizes]":[1,2]}""");
    }

    [Fact]
    public void Build_NoRules_SendsAnEmptyRuleListAndTheFallthroughVariation()
    {
        // A new Flag's default config: the "serves one Variation to everyone" staleness signal.
        RolloutSummary sent = SummaryOf(
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
        );

        sent.IsValid.ShouldBeTrue();
        sent.Rules.ShouldBeEmpty();
        sent.Fallthrough.ShouldBe(new ServeSummary("on", null));
    }

    [Fact]
    public void Build_RuleServingAVariation_SendsItsIndexConditionsAndVariation()
    {
        RolloutSummary sent = SummaryOf(
            """
            {"type":"rules","rules":[
              {"conditions":[{"attribute":"userId","operator":"in","values":["u-17","u-42","u-99"]}],
               "serve":{"variation":"on"}}],
             "fallthrough":{"variation":"off"}}
            """
        );

        RuleSummary rule = sent.Rules.ShouldHaveSingleItem();
        rule.Index.ShouldBe(0);
        rule.Conditions.ShouldBe([new ConditionSummary("userId", "in", 3)]);
        rule.Serve.ShouldBe(new ServeSummary("on", null));
        sent.Fallthrough.ShouldBe(new ServeSummary("off", null));
    }

    [Fact]
    public void Build_SplitServe_SendsEveryEntryWithItsWeightInOrder()
    {
        RolloutSummary sent = SummaryOf(
            """
            {"type":"rules","rules":[],
             "fallthrough":{"split":[{"variation":"off","weight":100},{"variation":"on","weight":0}]}}
            """
        );

        ServeSummary fallthrough = sent.Fallthrough.ShouldNotBeNull();
        fallthrough.Variation.ShouldBeNull();
        fallthrough.Split.ShouldNotBeNull().ShouldBe([new("off", 100m), new("on", 0m)]);
    }

    [Fact]
    public void Build_SeveralRulesAndConditions_KeepsRuleOrderAndEveryConditionWithoutItsValues()
    {
        RolloutSummary sent = SummaryOf(
            """
            {"type":"rules","rules":[
              {"conditions":[{"attribute":"roles","operator":"notIn","values":["staff"]},
                             {"attribute":"country","operator":"in","values":["NL","BE"]},
                             {"attribute":"seats","operator":"greaterThanOrEqual","values":[50]},
                             {"attribute":"isBeta","operator":"in","values":[true]}],
               "serve":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}},
              {"conditions":[{"attribute":"email","operator":"endsWith","values":["@acme.example"]}],
               "serve":{"variation":"on"}}],
             "fallthrough":{"variation":"off"}}
            """
        );

        sent.Rules.Select(r => r.Index).ShouldBe([0, 1]);
        sent.Rules[0]
            .Conditions.ShouldBe([
                new ConditionSummary("roles", "notIn", 1),
                new ConditionSummary("country", "in", 2),
                new ConditionSummary("seats", "greaterThanOrEqual", 1),
                new ConditionSummary("isBeta", "in", 1),
            ]);
        sent.Rules[0].Serve.Split.ShouldNotBeNull().ShouldBe([new("on", 50m), new("off", 50m)]);
        sent.Rules[1].Conditions.ShouldBe([new ConditionSummary("email", "endsWith", 1)]);
        sent.Rules[1].Serve.ShouldBe(new ServeSummary("on", null));
    }

    [Fact]
    public void Build_NoConditionValueIsSentAnywhere()
    {
        FlagDefinition flag = NewFlag("dark-mode", "Dark mode");
        flag.Configure(
            _production,
            isOn: true,
            offVariation: "off",
            """
            {"type":"rules","rules":[
              {"conditions":[{"attribute":"userId","operator":"in","values":["u-alice-1987"]},
                             {"attribute":"email","operator":"endsWith","values":["@initech.example"]},
                             {"attribute":"customer","operator":"contains","values":["Globex Corporation"]},
                             {"attribute":"seats","operator":"lessThan","values":[4242.5]}],
               "serve":{"variation":"on"}}],
             "fallthrough":{"variation":"off"}}
            """
        );

        string prompt = AiFlagAnalyzer.BuildProjectPrompt(
            FlagHealthInputBuilder.Build(Environments, [flag], new PromptSanitizer()),
            stalenessThresholdDays: 30
        );

        prompt.ShouldNotContain("u-alice-1987", Case.Insensitive);
        prompt.ShouldNotContain("initech", Case.Insensitive);
        prompt.ShouldNotContain("Globex", Case.Insensitive);
        // Not a whole number: four digits alone could occur in a timestamp's fraction of a second.
        prompt.ShouldNotContain("4242.5", Case.Insensitive);
        prompt.ShouldContain("\"Attribute\":\"customer\"", Case.Sensitive);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(500)]
    public void Build_SummaryOfARule_IsTheSameSizeWhateverTheNumberOfValues(int valueCount)
    {
        // The prompt stays bounded: 500 values cost no more than 5, beyond the digits of the count itself.
        string SerializedSummaryWithValues(int count) =>
            JsonSerializer.Serialize(
                SummaryOf(
                    JsonSerializer.Serialize(
                        new
                        {
                            type = "rules",
                            rules = new[]
                            {
                                new
                                {
                                    conditions = new[]
                                    {
                                        new
                                        {
                                            attribute = "userId",
                                            @operator = "in",
                                            values = Enumerable
                                                .Range(0, count)
                                                .Select(i => $"user-{i:000}@customer.example")
                                                .ToArray(),
                                        },
                                    },
                                    serve = new { variation = "on" },
                                },
                            },
                            fallthrough = new { variation = "off" },
                        }
                    )
                )
            );

        string sent = SerializedSummaryWithValues(valueCount);

        sent.ShouldBe(
            SerializedSummaryWithValues(1)
                .Replace("\"ValueCount\":1", $"\"ValueCount\":{valueCount}")
        );
        sent.ShouldNotContain("customer.example", Case.Insensitive);
    }

    [Theory]
    [InlineData("""{"type":"everyone","variation":"on"}""")]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"missing"}}""")]
    [InlineData("not json at all u-alice-1987")]
    public void Build_InvalidRollout_IsSentAsInvalidWithNothingOfItsDocument(string stored)
    {
        // A stored rollout that fails to parse, or serves a Variation not in the menu, evaluates to Reason Error.
        RolloutSummary sent = SummaryOf(stored);

        sent.ShouldBe(RolloutSummary.Invalid, RolloutSummaryComparer.Instance);
        JsonSerializer.Serialize(sent).ShouldBe("""{"IsValid":false,"Rules":[]}""");
    }

    [Fact]
    public void Build_KeyTheRealSanitizerRedacts_IsSentSanitized()
    {
        // The service maps the assessment back to the stored Key: see ProjectHealthAnalysisEndpointTests.
        FlagHealthInputBuilder
            .Build(
                Environments,
                [NewFlag("disregard-cache", "Cache bypass")],
                new PromptSanitizer()
            )
            .ShouldHaveSingleItem()
            .Key.ShouldBe("[REDACTED]-cache");
    }

    /// <summary>
    /// The summary the builder sends for <paramref name="rollout"/> in production, with a sanitizer that
    /// changes nothing, so the assertions are about the format alone. A stored rollout that isn't valid is
    /// written straight to the config, as corrupted data would be.
    /// </summary>
    private RolloutSummary SummaryOf(string rollout)
    {
        FlagDefinition flag = NewFlag("dark-mode", "Dark mode");
        flag.Configure(_production, isOn: true, offVariation: "off", rollout);
        return FlagHealthInputBuilder
            .Build(Environments, [flag], new IdentityPromptSanitizer())
            .ShouldHaveSingleItem()
            .Environments[1]
            .Rollout;
    }

    private FlagDefinition NewFlag(
        string key,
        string name,
        string? description = null,
        IReadOnlyList<string>? tags = null
    ) =>
        new(
            _project,
            key,
            name,
            [
                new Variation("off", VariationKind.Boolean, "false"),
                new Variation("on", VariationKind.Boolean, "true"),
            ],
            [_development, _production],
            description,
            tags
        );

    private sealed class IdentityPromptSanitizer : IPromptSanitizer
    {
        public string Sanitize(string input) => input;
    }

    /// <summary>Compares summaries by value, lists included: records compare lists by reference.</summary>
    private sealed class RolloutSummaryComparer : IEqualityComparer<RolloutSummary>
    {
        public static RolloutSummaryComparer Instance { get; } = new();

        public bool Equals(RolloutSummary? x, RolloutSummary? y) =>
            JsonSerializer.Serialize(x) == JsonSerializer.Serialize(y);

        public int GetHashCode(RolloutSummary obj) => JsonSerializer.Serialize(obj).GetHashCode();
    }

    /// <summary>Marks every value it sanitizes, so a test can see which fields went through it.</summary>
    private sealed class MarkingPromptSanitizer : IPromptSanitizer
    {
        public string Sanitize(string input) => $"S[{input}]";
    }
}
