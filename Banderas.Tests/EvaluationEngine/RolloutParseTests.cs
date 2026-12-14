using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The rollout parsing and validation the engine exposes for the server's config validator to reuse.
/// The evaluate tests cover which documents are invalid; these cover what the server gets back.
/// </summary>
[Trait("Category", "Unit")]
public sealed class RolloutParseTests
{
    [Fact]
    public void Parse_WhenValid_ReturnsTheTypedRollout()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"percentage","percentage":12.5,"variation":"on","otherwise":"off"}"""
        );

        result.IsValid.ShouldBeTrue();
        result.Errors.ShouldBeEmpty();
        result.Rollout.ShouldBe(new PercentageRollout(12.5m, "on", "off"));
    }

    [Fact]
    public void Parse_WhenInvalid_ReturnsEveryError()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"percentage","percentage":101,"variation":"","otherwise":"off"}"""
        );

        result.IsValid.ShouldBeFalse();
        result.Rollout.ShouldBeNull();
        result.Errors.Count.ShouldBe(2);
        result.Errors.ShouldContain(e => e.Contains("'percentage'", StringComparison.Ordinal));
        result.Errors.ShouldContain(e => e.Contains("'variation'", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_WithMenu_NamesEachVariationNotInTheMenu()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"roles","roles":["admin"],"variation":"green","otherwise":"blue"}""",
            ["on", "off"]
        );

        result.IsValid.ShouldBeFalse();
        result.Errors.Count.ShouldBe(2);
        result.Errors.ShouldContain(e => e.Contains("'green'", StringComparison.Ordinal));
        result.Errors.ShouldContain(e => e.Contains("'blue'", StringComparison.Ordinal));
    }

    // The errors reach API clients (config 400s, evaluation error messages), so a malformed document
    // must be described in contract terms, never with the parser's .NET type names (input security model §6).
    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"variation":"on"}""")]
    [InlineData("""{"type":5}""")]
    [InlineData("""{"type":"nope","variation":"on"}""")]
    [InlineData("""{"type":"everyone","variation":null}""")]
    [InlineData("""{"type":"percentage","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","percentage":"x","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":"admin","variation":"on","otherwise":"off"}""")]
    public void Parse_WhenMalformed_DescribesTheProblemWithoutDotNetTypeNames(string json)
    {
        RolloutParseResult result = Rollout.Parse(json);

        result.IsValid.ShouldBeFalse();
        string error = result.Errors.ShouldHaveSingleItem();
        error.ShouldNotContain("Banderas.", Case.Sensitive);
        error.ShouldNotContain("System.", Case.Sensitive);
        error.ShouldNotContain("constructor", Case.Insensitive);
        error.ShouldNotContain("LineNumber", Case.Sensitive);
    }

    [Theory]
    [InlineData("""{"variation":"on"}""")]
    [InlineData("""{"type":5}""")]
    [InlineData("""{"type":"nope","variation":"on"}""")]
    public void Parse_WithoutAKnownType_ListsTheRolloutTypes(string json)
    {
        string error = Rollout.Parse(json).Errors.ShouldHaveSingleItem();

        error.ShouldContain("'type'", Case.Sensitive);
        error.ShouldContain("everyone", Case.Sensitive);
        error.ShouldContain("percentage", Case.Sensitive);
        error.ShouldContain("roles", Case.Sensitive);
    }

    // Each type's own field list: a missing, null or wrongly typed field names them all.
    [Theory]
    [InlineData(
        """{"type":"percentage","variation":"on","otherwise":"off"}""",
        "'percentage' (a number from 0 to 100), 'variation' and 'otherwise' (strings)"
    )]
    [InlineData("""{"type":"everyone","variation":null}""", "'variation' (a string)")]
    [InlineData(
        """{"type":"roles","roles":"admin","variation":"on","otherwise":"off"}""",
        "'roles' (an array of strings), 'variation' and 'otherwise' (strings)"
    )]
    public void Parse_WhenAFieldIsMissingNullOrWronglyTyped_NamesTheTypesFields(
        string json,
        string fields
    )
    {
        string error = Rollout.Parse(json).Errors.ShouldHaveSingleItem();

        error.ShouldContain(fields, Case.Sensitive);
    }

    [Fact]
    public void Parse_WhenAFieldHasTheWrongType_GivesItsPath()
    {
        string error = Rollout
            .Parse("""{"type":"percentage","percentage":"x","variation":"on","otherwise":"off"}""")
            .Errors.ShouldHaveSingleItem();

        error.ShouldContain("$.percentage", Case.Sensitive);
    }

    [Fact]
    public void Parse_WhenTheProblemIsAtTheRoot_EndsTheMessageWithoutAPath()
    {
        // A missing field is reported at the root ("$"), which tells the reader nothing.
        string error = Rollout.Parse("""{"type":"everyone"}""").Errors.ShouldHaveSingleItem();

        error.ShouldEndWith("none of them null.", Case.Sensitive);
    }

    [Theory]
    [InlineData("""{"type":"everyone","variation":"on","bucketBy":"country"}""", "everyone")]
    [InlineData(
        """{"bucketBy":"country","type":"percentage","percentage":5,"variation":"on","otherwise":"off"}""",
        "percentage"
    )]
    [InlineData(
        """{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off","bucketBy":{"a":1}}""",
        "roles"
    )]
    public void Parse_WhenAFieldIsUnknown_ReportsItByName(string json, string type)
    {
        RolloutParseResult result = Rollout.Parse(json);

        result.IsValid.ShouldBeFalse();
        result
            .Errors.ShouldHaveSingleItem()
            .ShouldBe($"'bucketBy' isn't a field of a '{type}' rollout.");
    }

    [Fact]
    public void Parse_WhenSeveralFieldsAreUnknown_ReportsEachOnceInDocumentOrder()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"everyone","weight":1,"variation":"on","otherwise":"off","weight":2}"""
        );

        result.Errors.ShouldBe([
            "'weight' isn't a field of a 'everyone' rollout.",
            "'otherwise' isn't a field of a 'everyone' rollout.",
        ]);
    }

    [Fact]
    public void Parse_WhenEveryoneVariationIsBlank_NamesTheField()
    {
        string error = Rollout
            .Parse("""{"type":"everyone","variation":" "}""")
            .Errors.ShouldHaveSingleItem();

        error.ShouldBe("'variation' must name a Variation.");
    }

    // Only "otherwise" is blank, so the error can't come from "variation".
    [Theory]
    [InlineData("""{"type":"percentage","percentage":50,"variation":"on","otherwise":" "}""")]
    [InlineData("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":" "}""")]
    public void Parse_WhenOtherwiseIsBlank_NamesTheField(string json)
    {
        string error = Rollout.Parse(json).Errors.ShouldHaveSingleItem();

        error.ShouldBe("'otherwise' must name a Variation.");
    }

    [Fact]
    public void Parse_WhenOneOfSeveralRolesIsEmpty_IsInvalid()
    {
        string error = Rollout
            .Parse("""{"type":"roles","roles":["admin",""],"variation":"on","otherwise":"off"}""")
            .Errors.ShouldHaveSingleItem();

        error.ShouldContain("empty role", Case.Sensitive);
    }

    // ---------------------------------------------------------------- Variations served

    // Paths are relative to the rollout, as JsonException.Path writes them, without "$.".
    [Theory]
    [InlineData("""{"type":"everyone","variation":"on"}""", "variation=on")]
    [InlineData(
        """{"type":"percentage","percentage":10,"variation":"on","otherwise":"off"}""",
        "variation=on",
        "otherwise=off"
    )]
    [InlineData(
        """{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off"}""",
        "variation=on",
        "otherwise=off"
    )]
    public void VariationReferences_ListEachVariationFieldWithItsPath(
        string json,
        params string[] expected
    )
    {
        Rollout rollout = Rollout.Parse(json).Rollout.ShouldNotBeNull();

        rollout.VariationReferences.Select(r => $"{r.Path}={r.Key}").ShouldBe(expected);
    }

    [Fact]
    public void VariationKeys_AreTheDistinctKeysOfTheReferences()
    {
        Rollout rollout = new PercentageRollout(50m, "on", "on");

        rollout.VariationReferences.Count.ShouldBe(2);
        rollout.VariationKeys.ShouldBe(["on"]);
    }

    [Fact]
    public void CheckMenu_NamesEachFieldServingAMissingVariation_CaseSensitively()
    {
        Rollout rollout = new PercentageRollout(50m, "ON", "ON");

        rollout
            .CheckMenu(["on", "off"])
            .ShouldBe([
                // An older rollout type: named in the message, reported at the root (#160 removes them).
                new RolloutError(
                    "",
                    "'variation' serves Variation 'ON', which isn't in the Flag's menu."
                ),
                new RolloutError(
                    "",
                    "'otherwise' serves Variation 'ON', which isn't in the Flag's menu."
                ),
            ]);
        new EveryoneRollout("on").CheckMenu(["on", "off"]).ShouldBeEmpty();
    }

    [Fact]
    public void ToJson_WritesTheContractFieldNamesAndTypeDiscriminator()
    {
        string json = new RolesRollout(["admin"], "on", "off").ToJson();

        json.ShouldBe("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off"}""");
    }

    // ---------------------------------------------------------------- rules: errors carry the field's path

    private const string ValidRules = """
        {"type":"rules","rules":[
          {"conditions":[{"attribute":"userId","operator":"in","values":["u-17","u-42"]}],"serve":{"variation":"on"}},
          {"conditions":[{"attribute":"roles","operator":"notIn","values":["staff"]},{"attribute":"userId","operator":"notIn","values":["u-1"]}],"serve":{"variation":"off"}}
        ],"fallthrough":{"variation":"off"}}
        """;

    private static string Rules(string rule, string fallthrough = """{"variation":"off"}""") =>
        $$"""{"type":"rules","rules":[{{rule}}],"fallthrough":{{fallthrough}}}""";

    private static string RuleWith(string condition, string serve = """{"variation":"on"}""") =>
        $$"""{"conditions":[{{condition}}],"serve":{{serve}}}""";

    [Fact]
    public void Parse_WhenRulesIsValid_ReturnsTheRulesAndFallthrough()
    {
        RulesRollout rollout = Rollout.Parse(ValidRules).Rollout.ShouldBeOfType<RulesRollout>();

        rollout.Rules.Count.ShouldBe(2);
        rollout.Rules[0].Conditions.ShouldHaveSingleItem().Values.ShouldBe(["u-17", "u-42"]);
        rollout.Rules[1].Conditions[0].Attribute.ShouldBe("roles");
        rollout.Rules[1].Conditions[0].Operator.ShouldBe("notIn");
        rollout.Fallthrough.Variation.ShouldBe("off");
    }

    [Theory]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"variation":"on"},"bucketBy":"x"}""",
        "bucketBy",
        "'bucketBy' isn't a field of a 'rules' rollout."
    )]
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[],"serve":{"split":[{"variation":"on","weight":100,"seed":1}]}}],"fallthrough":{"variation":"on"}}""",
        "rules[0].serve.split[0].seed",
        "'seed' isn't a field of 'rules[0].serve.split[0]'."
    )]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"variation":"on","weight":1}}""",
        "fallthrough.weight",
        "'weight' isn't a field of 'fallthrough'."
    )]
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["a"],"not":true}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"on"}}""",
        "rules[0].conditions[0].not",
        "'not' isn't a field of 'rules[0].conditions[0]'."
    )]
    public void Parse_WhenAFieldAnywhereIsUnknown_ReportsItAtItsPath(
        string json,
        string path,
        string message
    )
    {
        // The unknown field wins over the Rule's other problems (no Conditions): it is reported alone.
        Rollout.Parse(json).FieldErrors.ShouldBe([new RolloutError(path, message)]);
    }

    [Fact]
    public void Parse_WhenSeveralNestedFieldsAreUnknown_ReportsEachInDocumentOrder()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"rules","rules":[{"conditions":[],"serve":{"variation":"on","x":1}}],"fallthrough":{"variation":"on","y":2},"z":3}"""
        );

        result.FieldErrors.Select(e => e.Path).ShouldBe(["rules[0].serve.x", "fallthrough.y", "z"]);
    }

    [Theory]
    [InlineData(
        """{"attribute":"userId","operator":"in","values":[[5]]}""",
        "rules[0].conditions[0].values[0]"
    )]
    [InlineData("""{"attribute":"userId","values":["a"]}""", "rules[0].conditions[0]")]
    [InlineData(
        """{"attribute":"userId","operator":null,"values":["a"]}""",
        "rules[0].conditions[0].operator"
    )]
    public void Parse_WhenANestedFieldIsMissingNullOrWronglyTyped_ReportsItAtItsPath(
        string condition,
        string path
    )
    {
        RolloutError error = Rollout
            .Parse(Rules(RuleWith(condition)))
            .FieldErrors.ShouldHaveSingleItem();

        error.Path.ShouldBe(path);
        error.Message.ShouldBe(
            $"'{path}' is missing a required field, is null, or holds a value of the wrong type."
        );
    }

    [Theory]
    [InlineData("""{"type":"rules","rules":[]}""")]
    [InlineData("""{"type":"rules","fallthrough":{"variation":"on"}}""")]
    public void Parse_WhenATopLevelRulesFieldIsMissing_NamesTheFields(string json)
    {
        RolloutError error = Rollout.Parse(json).FieldErrors.ShouldHaveSingleItem();

        error.Path.ShouldBeEmpty();
        error.Message.ShouldBe(
            "A 'rules' rollout needs 'rules' (an array of Rules) and 'fallthrough' (an object with a 'variation' or a 'split'), none of them null."
        );
    }

    [Theory]
    [InlineData(
        """{"conditions":[],"serve":{"variation":"on"}}""",
        "rules[0].conditions",
        "'rules[0].conditions' must hold at least one Condition."
    )]
    [InlineData(
        """{"conditions":[null],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0]",
        "'rules[0].conditions[0]' must be a Condition, not null."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"","operator":"in","values":["NL"]}],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0].attribute",
        "'rules[0].conditions[0].attribute' must name an Attribute."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"userId","operator":"matches","values":["u-"]}],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0].operator",
        "'rules[0].conditions[0].operator' is 'matches': it must be one of 'in', 'notIn', 'startsWith', 'endsWith', 'contains', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual'."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"userId","operator":"in","values":[]}],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0].values",
        "'rules[0].conditions[0].values' must hold at least one value."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"roles","operator":"in","values":["staff",""]}],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0].values[1]",
        "'rules[0].conditions[0].values[1]' must be a non-empty string."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"roles","operator":"in","values":[null]}],"serve":{"variation":"on"}}""",
        "rules[0].conditions[0].values[0]",
        "'rules[0].conditions[0].values[0]' must be a string, a number or a boolean, not null."
    )]
    [InlineData(
        """{"conditions":[{"attribute":"userId","operator":"in","values":["a"]}],"serve":{"variation":" "}}""",
        "rules[0].serve.variation",
        "'rules[0].serve.variation' must name a Variation."
    )]
    public void Parse_WhenARuleIsInvalid_ReportsItAtItsPath(
        string rule,
        string path,
        string message
    )
    {
        Rollout.Parse(Rules(rule)).FieldErrors.ShouldBe([new RolloutError(path, message)]);
    }

    [Fact]
    public void Parse_WhenARuleIsNull_ReportsIt()
    {
        Rollout
            .Parse(Rules("null"))
            .FieldErrors.ShouldBe([
                new RolloutError("rules[0]", "'rules[0]' must be a Rule, not null."),
            ]);
    }

    [Fact]
    public void Parse_WhenTheFallthroughVariationIsBlank_ReportsItAtItsPath()
    {
        Rollout
            .Parse("""{"type":"rules","rules":[],"fallthrough":{"variation":""}}""")
            .FieldErrors.ShouldBe([
                new RolloutError(
                    "fallthrough.variation",
                    "'fallthrough.variation' must name a Variation."
                ),
            ]);
    }

    [Fact]
    public void Parse_WhenSeveralRuleFieldsAreInvalid_ReportsEveryOne()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"","operator":"y","values":[]}],"serve":{"variation":""}}],"fallthrough":{"variation":""}}"""
        );

        result
            .FieldErrors.Select(e => e.Path)
            .ShouldBe([
                "rules[0].conditions[0].attribute",
                "rules[0].conditions[0].operator",
                "rules[0].conditions[0].values",
                "rules[0].serve.variation",
                "fallthrough.variation",
            ]);
        result.Errors.Count.ShouldBe(5);
    }

    [Fact]
    public void Parse_WithMenu_ReportsEachRuleServeNotInTheMenuAtItsPath()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["a"]}],"serve":{"variation":"blue"}}],"fallthrough":{"variation":"blue"}}""",
            ["on", "off"]
        );

        result
            .FieldErrors.Select(e => e.Path)
            .ShouldBe(["rules[0].serve.variation", "fallthrough.variation"]);
    }

    [Fact]
    public void VariationReferences_OfRules_ListEachServeThenTheFallthrough()
    {
        Rollout rollout = Rollout.Parse(ValidRules).Rollout.ShouldNotBeNull();

        rollout
            .VariationReferences.Select(r => $"{r.Path}={r.Key}")
            .ShouldBe([
                "rules[0].serve.variation=on",
                "rules[1].serve.variation=off",
                "fallthrough.variation=off",
            ]);
        rollout.VariationKeys.ShouldBe(["on", "off"]);
    }

    [Fact]
    public void ToJson_OfRules_WritesTheContractFieldNamesInOrder()
    {
        string json = Rollout
            .Parse(
                """{"fallthrough":{"variation":"off"},"rules":[{"serve":{"variation":"on"},"conditions":[{"values":["b","a"],"operator":"in","attribute":"roles"}]}],"type":"rules"}"""
            )
            .Rollout.ShouldNotBeNull()
            .ToJson();

        json.ShouldBe(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["b","a"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );
    }

    [Theory]
    [InlineData("[]", "The rollout must be a JSON object.")]
    [InlineData("not json", "The rollout isn't valid JSON.")]
    public void Parse_WhenNotAnObject_SaysSo(string json, string message)
    {
        Rollout.Parse(json).FieldErrors.ShouldBe([new RolloutError("", message)]);
    }

    [Fact]
    public void Parse_WhenAnUnknownFieldIsInALaterRule_ReportsThatRulesPath()
    {
        RolloutParseResult result = Rollout.Parse(
            """{"type":"rules","rules":[{"conditions":[],"serve":{"variation":"on"}},{"conditions":[],"serve":{"variation":"on"}},{"conditions":[],"serve":{"variation":"on","x":1}}],"fallthrough":{"variation":"on"}}"""
        );

        result.FieldErrors.Select(e => e.Path).ShouldBe(["rules[2].serve.x"]);
    }

    [Fact]
    public void Parse_WhenANestedObjectHasAFieldNamedType_ReportsItAsUnknown()
    {
        // "type" is the discriminator only at the root.
        Rollout
            .Parse("""{"type":"rules","rules":[],"fallthrough":{"variation":"on","type":"x"}}""")
            .FieldErrors.ShouldBe([
                new RolloutError("fallthrough.type", "'type' isn't a field of 'fallthrough'."),
            ]);
    }

    // The unknown-field walk visits these before the structural error is described: it must skip a value
    // that isn't the kind the format expects, never throw.
    [Theory]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":"on"}""", "fallthrough")]
    [InlineData("""{"type":"rules","rules":{"a":1},"fallthrough":{"variation":"on"}}""", "rules")]
    [InlineData("""{"type":"rules","rules":["x"],"fallthrough":{"variation":"on"}}""", "rules[0]")]
    public void Parse_WhenAFieldHasTheWrongKindOfValue_ReportsItWithoutThrowing(
        string json,
        string path
    )
    {
        RolloutError error = Rollout.Parse(json).FieldErrors.ShouldHaveSingleItem();

        error.Path.ShouldBe(path);
    }

    // ---------------------------------------------------------------- rules: Splits (#158)

    private static string SplitOf(params (string Variation, string Weight)[] entries) =>
        $$"""{"split":[{{string.Join(
            ",",
            entries.Select(e => $$"""{"variation":"{{e.Variation}}","weight":{{e.Weight}}}""")
        )}}]}""";

    [Fact]
    public void Parse_WhenASplitIsValid_ReturnsItsEntriesInOrder()
    {
        RulesRollout rollout = Rollout
            .Parse(Rules(RuleWith(UserIn, SplitOf(("b", "33.33"), ("a", "0"), ("c", "66.67")))))
            .Rollout.ShouldBeOfType<RulesRollout>();

        rollout
            .Rules[0]
            .Serve.Split.ShouldNotBeNull()
            .ShouldBe([new("b", 33.33m), new("a", 0m), new("c", 66.67m)]);
        rollout.Rules[0].Serve.Variation.ShouldBeNull();
    }

    [Theory]
    [InlineData(
        """{"variation":"on","split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}""",
        "fallthrough",
        "'fallthrough' must have exactly one of 'variation' (one Variation) or 'split' (a weighted Split)."
    )]
    [InlineData(
        "{}",
        "fallthrough",
        "'fallthrough' must have exactly one of 'variation' (one Variation) or 'split' (a weighted Split)."
    )]
    [InlineData(
        """{"variation":null}""",
        "fallthrough",
        "'fallthrough' must have exactly one of 'variation' (one Variation) or 'split' (a weighted Split)."
    )]
    [InlineData(
        """{"split":[{"variation":"on","weight":100}]}""",
        "fallthrough.split",
        "'fallthrough.split' must hold at least 2 entries."
    )]
    [InlineData(
        """{"split":[{"variation":"on","weight":50},{"variation":"off","weight":49.99}]}""",
        "fallthrough.split",
        "'fallthrough.split' weights must add up to exactly 100, but they add up to 99.99."
    )]
    [InlineData(
        """{"split":[{"variation":"on","weight":50.005},{"variation":"off","weight":49.995}]}""",
        "fallthrough.split[0].weight",
        "'fallthrough.split[0].weight' allows at most two decimal places, but it is 50.005."
    )]
    [InlineData(
        """{"split":[{"variation":"on","weight":-0.01},{"variation":"off","weight":100.01}]}""",
        "fallthrough.split[0].weight",
        "'fallthrough.split[0].weight' must be from 0 to 100, but it is -0.01."
    )]
    [InlineData(
        """{"split":[{"variation":"on","weight":50},{"variation":"on","weight":50}]}""",
        "fallthrough.split[1].variation",
        "'fallthrough.split[1].variation' repeats Variation 'on': each Variation appears once in a Split."
    )]
    [InlineData(
        """{"split":[{"variation":" ","weight":50},{"variation":"on","weight":50}]}""",
        "fallthrough.split[0].variation",
        "'fallthrough.split[0].variation' must name a Variation."
    )]
    [InlineData(
        """{"split":[null,{"variation":"on","weight":100}]}""",
        "fallthrough.split[0]",
        "'fallthrough.split[0]' must be a Split entry, not null."
    )]
    public void Parse_WhenTheFallthroughSplitIsInvalid_ReportsTheFirstErrorAtItsPath(
        string fallthrough,
        string path,
        string message
    )
    {
        Rollout
            .Parse($$"""{"type":"rules","rules":[],"fallthrough":{{fallthrough}}}""")
            .FieldErrors[0]
            .ShouldBe(new RolloutError(path, message));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"variation":null,"split":null}""")]
    public void Parse_WhenAServeHasNeitherShape_ReportsOnlyThat(string fallthrough)
    {
        Rollout
            .Parse($$"""{"type":"rules","rules":[],"fallthrough":{{fallthrough}}}""")
            .FieldErrors.Select(e => e.Path)
            .ShouldBe(["fallthrough"]);
    }

    [Fact]
    public void Parse_WhenASplitWeightHasThreeDecimalPlaces_DoesNotAlsoReportTheSum()
    {
        Rollout
            .Parse(Rules(RuleWith(UserIn, SplitOf(("on", "50.005"), ("off", "50")))))
            .FieldErrors.Select(e => e.Path)
            .ShouldBe(["rules[0].serve.split[0].weight"]);
    }

    [Fact]
    public void Parse_WhenSplitWeightsAreInvalid_DoesNotAlsoReportTheirSum()
    {
        Rollout
            .Parse(Rules(RuleWith(UserIn, SplitOf(("on", "101"), ("off", "0")))))
            .FieldErrors.Select(e => e.Path)
            .ShouldBe(["rules[0].serve.split[0].weight"]);
    }

    [Fact]
    public void Parse_WhenASplitHasOneEntryOfTheWrongWeight_ReportsBothCountAndSum()
    {
        Rollout
            .Parse(Rules(RuleWith(UserIn, SplitOf(("on", "50")))))
            .FieldErrors.Select(e => e.Path)
            .ShouldBe(["rules[0].serve.split", "rules[0].serve.split"]);
    }

    [Theory]
    [InlineData("100", "0")]
    [InlineData("0.01", "99.99")]
    [InlineData("50.0", "50.00")]
    public void Parse_AcceptsSplitWeightsAtTheEdges(string first, string second)
    {
        Rollout
            .Parse(Rules(RuleWith(UserIn, SplitOf(("on", first), ("off", second)))))
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Parse_WithMenu_ReportsEachSplitEntryNotInTheMenuAtItsPath()
    {
        RolloutParseResult result = Rollout.Parse(
            Rules(
                RuleWith(UserIn, SplitOf(("on", "50"), ("blue", "50"))),
                SplitOf(("green", "10"), ("off", "90"))
            ),
            ["on", "off"]
        );

        result.FieldErrors.ShouldBe([
            new RolloutError(
                "rules[0].serve.split[1].variation",
                "'rules[0].serve.split[1].variation' serves Variation 'blue', which isn't in the Flag's menu."
            ),
            new RolloutError(
                "fallthrough.split[0].variation",
                "'fallthrough.split[0].variation' serves Variation 'green', which isn't in the Flag's menu."
            ),
        ]);
    }

    [Fact]
    public void VariationReferences_OfSplits_ListEachEntryInDocumentOrder()
    {
        Rollout rollout = Rollout
            .Parse(
                Rules(
                    RuleWith(UserIn, SplitOf(("b", "50"), ("a", "50"))),
                    SplitOf(("a", "0"), ("off", "100"))
                )
            )
            .Rollout.ShouldNotBeNull();

        rollout
            .VariationReferences.Select(r => $"{r.Path}={r.Key}")
            .ShouldBe([
                "rules[0].serve.split[0].variation=b",
                "rules[0].serve.split[1].variation=a",
                "fallthrough.split[0].variation=a",
                "fallthrough.split[1].variation=off",
            ]);
        rollout.VariationKeys.ShouldBe(["b", "a", "off"]);
    }

    [Fact]
    public void ToJson_OfASplit_WritesOnlyTheSplitAndKeepsEntryOrder()
    {
        string json = Rollout
            .Parse(
                Rules(
                    RuleWith(UserIn, SplitOf(("b", "50.5"), ("a", "49.5"))),
                    """{"variation":"off"}"""
                )
            )
            .Rollout.ShouldNotBeNull()
            .ToJson();

        json.ShouldBe(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["a"]}],"serve":{"split":[{"variation":"b","weight":50.5},{"variation":"a","weight":49.5}]}}],"fallthrough":{"variation":"off"}}"""
        );
    }

    // ---------------------------------------------------------------- rules: Attributes and operators (#159)

    [Theory]
    [InlineData(
        """{"attribute":"country","operator":"in","values":["NL",5]}""",
        "rules[0].conditions[0].values",
        "'rules[0].conditions[0].values' must all be of one type: strings, numbers or booleans."
    )]
    [InlineData(
        """{"attribute":"email","operator":"endsWith","values":["@a.com",true]}""",
        "rules[0].conditions[0].values[1]",
        "'rules[0].conditions[0].values[1]' must be a string: 'endsWith' compares strings."
    )]
    [InlineData(
        """{"attribute":"email","operator":"contains","values":[""]}""",
        "rules[0].conditions[0].values[0]",
        "'rules[0].conditions[0].values[0]' must be a non-empty string."
    )]
    [InlineData(
        """{"attribute":"seats","operator":"greaterThan","values":[1,2]}""",
        "rules[0].conditions[0].values",
        "'rules[0].conditions[0].values' must hold exactly one number: 'greaterThan' compares with one value."
    )]
    [InlineData(
        """{"attribute":"seats","operator":"lessThanOrEqual","values":["5"]}""",
        "rules[0].conditions[0].values[0]",
        "'rules[0].conditions[0].values[0]' must be a number: 'lessThanOrEqual' compares numbers."
    )]
    [InlineData(
        """{"attribute":"roles","operator":"startsWith","values":["sta"]}""",
        "rules[0].conditions[0].operator",
        "'rules[0].conditions[0].operator' is 'startsWith': 'roles' allows only 'in' and 'notIn'."
    )]
    [InlineData(
        """{"attribute":"roles","operator":"notIn","values":[1]}""",
        "rules[0].conditions[0].values[0]",
        "'rules[0].conditions[0].values[0]' must be a string: 'roles' are strings."
    )]
    public void Parse_WhenAConditionsValuesDontSuitItsOperator_ReportsItAtItsPath(
        string condition,
        string path,
        string message
    )
    {
        Rollout
            .Parse(Rules(RuleWith(condition)))
            .FieldErrors.ShouldBe([new RolloutError(path, message)]);
    }

    [Theory]
    [InlineData(
        """{"attribute":"seats","operator":"greaterThan","values":[]}""",
        "rules[0].conditions[0].values",
        "'rules[0].conditions[0].values' must hold at least one value."
    )]
    [InlineData(
        """{"attribute":"seats","operator":"between","values":["a",1]}""",
        "rules[0].conditions[0].operator",
        "'rules[0].conditions[0].operator' is 'between': it must be one of 'in', 'notIn', 'startsWith', 'endsWith', 'contains', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual'."
    )]
    public void Parse_WhenAConditionHasOneProblem_ReportsOnlyThat(
        string condition,
        string path,
        string message
    )
    {
        // An empty list isn't also "not exactly one number"; values of an unknown operator aren't type-checked.
        Rollout
            .Parse(Rules(RuleWith(condition)))
            .FieldErrors.ShouldBe([new RolloutError(path, message)]);
    }

    [Theory]
    [InlineData("""["a"]""")]
    [InlineData("""{"a":1}""")]
    [InlineData("1e30")]
    public void Parse_WhenAValueIsntAStringNumberOrBoolean_ReportsItAtItsPath(string value)
    {
        RolloutError error = Rollout
            .Parse(
                Rules(RuleWith($$"""{"attribute":"seats","operator":"in","values":[{{value}}]}"""))
            )
            .FieldErrors.ShouldHaveSingleItem();

        error.Path.ShouldBe("rules[0].conditions[0].values[0]");
    }

    [Fact]
    public void Parse_WhenAConditionUsesEveryOperatorOnAnAttribute_ReturnsTheTypedValues()
    {
        Condition condition = Rollout
            .Parse(
                Rules(
                    RuleWith("""{"attribute":"plan.tier","operator":"in","values":[true,false]}""")
                )
            )
            .Rollout.ShouldBeOfType<RulesRollout>()
            .Rules[0]
            .Conditions[0];

        condition.Attribute.ShouldBe("plan.tier");
        condition.Values.ShouldBe([
            AttributeValue.FromBoolean(true),
            AttributeValue.FromBoolean(false),
        ]);
    }

    [Fact]
    public void ToJson_OfTypedValues_KeepsEachTypeAndTheNumbersAsWritten()
    {
        string json = Rollout
            .Parse(
                Rules(
                    RuleWith("""{"attribute":"seats","operator":"in","values":[0.30,50,-1.5]}""")
                        + ","
                        + RuleWith("""{"attribute":"isBeta","operator":"notIn","values":[false]}""")
                )
            )
            .Rollout.ShouldNotBeNull()
            .ToJson();

        json.ShouldBe(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"seats","operator":"in","values":[0.30,50,-1.5]}],"serve":{"variation":"on"}},{"conditions":[{"attribute":"isBeta","operator":"notIn","values":[false]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );
    }

    private const string UserIn = """{"attribute":"userId","operator":"in","values":["a"]}""";
}
