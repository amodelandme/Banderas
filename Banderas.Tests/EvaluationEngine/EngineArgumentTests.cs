using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The engine's public methods reject null arguments with <see cref="ArgumentNullException"/> naming the
/// parameter, as their docs promise. Without the guards some would fail later with a less useful exception,
/// and <see cref="Bucketing.GetBucket"/> would silently hash a null as an empty string.
/// </summary>
[Trait("Category", "Unit")]
public sealed class EngineArgumentTests
{
    private static readonly Ruleset AnyRuleset = TestRulesets.With(TestRulesets.Flag("checkout"));
    private static readonly EvaluationContext AnyUser = new("user-1");

    [Theory]
    [InlineData(null, TestRulesets.Salt, "user-1", "flagKey")]
    [InlineData("checkout", null, "user-1", "salt")]
    [InlineData("checkout", TestRulesets.Salt, null, "userId")]
    public void GetBucket_WhenAnArgumentIsNull_Throws(
        string? flagKey,
        string? salt,
        string? userId,
        string parameter
    )
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Bucketing.GetBucket(flagKey!, salt!, userId!)
        );

        ex.ParamName.ShouldBe(parameter);
    }

    [Fact]
    public void Evaluate_WhenRulesetIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Evaluator.Evaluate(null!, "checkout", AnyUser)
        );

        ex.ParamName.ShouldBe("ruleset");
    }

    [Fact]
    public void Evaluate_WhenFlagKeyIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Evaluator.Evaluate(AnyRuleset, null!, AnyUser)
        );

        ex.ParamName.ShouldBe("flagKey");
    }

    [Fact]
    public void Evaluate_WhenContextIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Evaluator.Evaluate(AnyRuleset, "checkout", null!)
        );

        ex.ParamName.ShouldBe("context");
    }

    [Fact]
    public void ParseWithMenu_WhenVariationKeysIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Rollout.Parse("""{"type":"everyone","variation":"on"}""", null!)
        );

        ex.ParamName.ShouldBe("variationKeys");
    }

    [Fact]
    public void ParseWithMenu_WhenVariationKeysIsNull_ThrowsEvenForAnInvalidDocument()
    {
        // The caller's bug is reported before parsing, not hidden behind the document's errors.
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            Rollout.Parse("not json", null!)
        );

        ex.ParamName.ShouldBe("variationKeys");
    }

    [Fact]
    public void CheckMenu_WhenVariationKeysIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            new EveryoneRollout("on").CheckMenu(null!)
        );

        ex.ParamName.ShouldBe("variationKeys");
    }

    [Fact]
    public void Matches_WhenUserRolesIsNull_Throws()
    {
        RolesRollout rollout = new(["admin"], "on", "off");

        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() =>
            rollout.Matches(null!)
        );

        ex.ParamName.ShouldBe("userRoles");
    }

    [Fact]
    public void Ruleset_WhenFlagsIsNull_Throws()
    {
        ArgumentNullException ex = Should.Throw<ArgumentNullException>(() => new Ruleset(null!));

        ex.ParamName.ShouldBe("flags");
    }

    [Fact]
    public void Ruleset_WhenTwoFlagsShareAKey_ThrowsNamingTheKey()
    {
        ArgumentException ex = Should.Throw<ArgumentException>(() =>
            TestRulesets.With(TestRulesets.Flag("checkout"), TestRulesets.Flag("checkout"))
        );

        ex.ParamName.ShouldBe("flags");
        ex.Message.ShouldContain("'checkout'", Case.Sensitive);
    }
}
