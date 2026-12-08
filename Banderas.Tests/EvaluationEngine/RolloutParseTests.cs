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

    [Fact]
    public void ToJson_WritesTheContractFieldNamesAndTypeDiscriminator()
    {
        string json = new RolesRollout(["admin"], "on", "off").ToJson();

        json.ShouldBe("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off"}""");
    }
}
