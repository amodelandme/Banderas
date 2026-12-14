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
    public void CheckMenu_NamesEachMissingVariationOnce_CaseSensitively()
    {
        Rollout rollout = new PercentageRollout(50m, "ON", "ON");

        rollout
            .CheckMenu(["on", "off"])
            .ShouldBe(["The rollout serves Variation 'ON', which isn't in the Flag's menu."]);
        new EveryoneRollout("on").CheckMenu(["on", "off"]).ShouldBeEmpty();
    }

    [Fact]
    public void ToJson_WritesTheContractFieldNamesAndTypeDiscriminator()
    {
        string json = new RolesRollout(["admin"], "on", "off").ToJson();

        json.ShouldBe("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off"}""");
    }
}
