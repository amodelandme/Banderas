using System.Globalization;
using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The engine's public evaluate call (spec #84, seam 1): Ruleset + Flag Key + context → Evaluation Detail.
/// </summary>
[Trait("Category", "Unit")]
public sealed class EvaluatorTests
{
    private static readonly EvaluationContext AnyUser = new("user-1");

    [Fact]
    public void Evaluate_WhenKeyIsNotInRuleset_ReturnsFlagNotFoundError()
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout"));

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "missing", AnyUser);

        detail.FlagKey.ShouldBe("missing");
        detail.Reason.ShouldBe(EvaluationReason.Error);
        detail.ErrorCode.ShouldBe(EvaluationErrorCode.FlagNotFound);
        detail.VariationKey.ShouldBeNull();
        detail.Value.ShouldBeNull();
        detail.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Evaluate_WhenFlagIsOff_ServesOffVariationWithReasonDisabled()
    {
        // The rollout would serve "on", and it's even invalid: being off wins before the rollout is read.
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", rollout: "{not json", isOn: false)
        );

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "checkout", AnyUser);

        detail.ShouldBe(
            new EvaluationDetail("checkout", "off", "false", EvaluationReason.Disabled, null, null)
        );
    }

    /// <summary>No Rules; the Fallthrough serves <paramref name="variation"/>.</summary>
    private static string Fallthrough(string variation) =>
        $$$"""{"type":"rules","rules":[],"fallthrough":{"variation":"{{{variation}}}"}}""";

    [Fact]
    public void Evaluate_WhenNoRuleApplies_ServesTheFallthroughVariationWithReasonDefault()
    {
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", rollout: Fallthrough("on"))
        );

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "checkout", AnyUser);

        detail.ShouldBe(
            new EvaluationDetail("checkout", "on", "true", EvaluationReason.Default, null, null)
        );
    }

    // Buckets below come from the golden vectors (an independent implementation): with this Key and
    // salt, "user-123" is in Bucket 9,028, "alice" in 8,192 and "  alice  " in 4,428.
    private const string DashboardKey = "new-dashboard";
    private const string DashboardSalt = "8f3a1c0e5b7d9f2468ace0135796bdf0";

    /// <summary>A Fallthrough Split: <paramref name="onWeight"/> to "on", the rest to "off".</summary>
    private static Ruleset SplitAll(string onWeight, string? salt = DashboardSalt) =>
        TestRulesets.With(
            TestRulesets.Flag(
                DashboardKey,
                rollout: $$$"""{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":{{{onWeight}}}},{"variation":"off","weight":{{{Remainder(onWeight)}}}}]}}""",
                salt: salt!
            )
        );

    private static string Remainder(string weight) =>
        (100m - decimal.Parse(weight, CultureInfo.InvariantCulture)).ToString(
            CultureInfo.InvariantCulture
        );

    [Theory]
    [InlineData("90.29")] // threshold 9,029: Bucket 9,028 is below it
    [InlineData("100")]
    public void Evaluate_WhenTheUsersBucketIsBelowTheFirstWeight_ServesTheFirstEntryWithReasonSplit(
        string onWeight
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(
            SplitAll(onWeight),
            DashboardKey,
            new("user-123")
        );

        detail.ShouldBe(
            new EvaluationDetail(DashboardKey, "on", "true", EvaluationReason.Split, null, null)
        );
    }

    [Theory]
    [InlineData("90.28")] // threshold 9,028: Bucket 9,028 isn't below it
    [InlineData("0")]
    public void Evaluate_WhenTheUsersBucketIsAtOrAboveTheFirstWeight_ServesTheNextEntryWithReasonSplit(
        string onWeight
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(
            SplitAll(onWeight),
            DashboardKey,
            new("user-123")
        );

        detail.ShouldBe(
            new EvaluationDetail(DashboardKey, "off", "false", EvaluationReason.Split, null, null)
        );
    }

    [Fact]
    public void Evaluate_UsesTheUserIdExactlyAsGiven()
    {
        // At 50%, "alice" (Bucket 8,192) is out and "  alice  " (Bucket 4,428) is in. Trimming would put both out.
        Ruleset ruleset = SplitAll("50");

        Evaluator.Evaluate(ruleset, DashboardKey, new("alice")).VariationKey.ShouldBe("off");
        Evaluator.Evaluate(ruleset, DashboardKey, new("  alice  ")).VariationKey.ShouldBe("on");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Evaluate_WhenASplitIsReachedWithoutAUserId_ReturnsTargetingKeyMissing(
        string? userId
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(SplitAll("50"), DashboardKey, new(userId));

        ShouldBeError(detail, EvaluationErrorCode.TargetingKeyMissing);
    }

    [Fact]
    public void Evaluate_WhenNoSplitIsReached_NeedsNoUserId()
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout"));

        Evaluator
            .Evaluate(ruleset, "checkout", new(null))
            .Reason.ShouldBe(EvaluationReason.Default);
    }

    /// <summary>One Rule, <c>roles in</c> <paramref name="roles"/>, serving "on"; the Fallthrough serves "off".</summary>
    private static Ruleset Roles(string roles = """["admin","beta-tester"]""") =>
        TestRulesets.With(
            TestRulesets.Flag(
                "checkout",
                rollout: $$$"""{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":{{{roles}}}}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
            )
        );

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("Beta-Tester")]
    public void Evaluate_WhenUserHasAListedRole_ServesTheRulesVariationWithReasonTargetingMatch(
        string role
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(
            Roles(),
            "checkout",
            new("user-1", ["viewer", role])
        );

        detail.ShouldBe(
            new EvaluationDetail(
                "checkout",
                "on",
                "true",
                EvaluationReason.TargetingMatch,
                null,
                null
            )
            {
                RuleIndex = 0,
            }
        );
    }

    // Roles fold ASCII letters only, so every SDK language reproduces the match exactly (#156).
    [Theory]
    [InlineData("admin", "Admin")]
    [InlineData("zone", "ZONE")] // both ends of A–Z fold
    [InlineData("équipe", "équipe")]
    [InlineData("ÉQUIPE", "Équipe")]
    [InlineData("Admin-Ä", "admin-Ä")]
    public void Evaluate_WhenRolesDifferOnlyInAsciiCase_ServesTheRulesVariationWithReasonTargetingMatch(
        string listed,
        string role
    )
    {
        Evaluator
            .Evaluate(Roles($"[\"{listed}\"]"), "checkout", new("user-1", [role]))
            .Reason.ShouldBe(EvaluationReason.TargetingMatch);
    }

    [Theory]
    [InlineData("équipe", "ÉQUIPE")] // É/é aren't ASCII letters
    [InlineData("ÉQUIPE", "équipe")]
    [InlineData("admin-ä", "admin-Ä")]
    [InlineData("ı", "I")] // Turkish dotless i
    [InlineData("kelvin", "Kelvin")] // Kelvin sign, which OrdinalIgnoreCase folds to 'k'
    public void Evaluate_WhenRolesDifferInNonAsciiCase_ServesTheFallthroughWithReasonDefault(
        string listed,
        string role
    )
    {
        Evaluator
            .Evaluate(Roles($"[\"{listed}\"]"), "checkout", new("user-1", [role]))
            .Reason.ShouldBe(EvaluationReason.Default);
    }

    [Theory]
    [InlineData("viewer")]
    [InlineData("admins")]
    [InlineData("admi")]
    [InlineData(" admin")] // exact input: never trimmed
    [InlineData("admin ")]
    public void Evaluate_WhenUserHasNoListedRole_ServesTheFallthroughWithReasonDefault(string role)
    {
        EvaluationDetail detail = Evaluator.Evaluate(Roles(), "checkout", new("user-1", [role]));

        detail.ShouldBe(
            new EvaluationDetail("checkout", "off", "false", EvaluationReason.Default, null, null)
        );
    }

    [Fact]
    public void Evaluate_WhenUserHasNoRoles_ServesTheFallthroughWithReasonDefault()
    {
        Evaluator
            .Evaluate(Roles(), "checkout", new("user-1"))
            .Reason.ShouldBe(EvaluationReason.Default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"rules":[],"fallthrough":{"variation":"on"}}""")] // no type
    [InlineData("""{"type":"weighted","rules":[],"fallthrough":{"variation":"on"}}""")] // unknown type
    [InlineData("""{"type":"rules","rules":[]}""")] // missing field
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":""}}""")]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":42}}""")]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{}}""")]
    // An unknown field fails closed (ADR-0013): an older reader never guesses past a newer field.
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"variation":"on"},"bucketBy":"country"}"""
    )]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"on","x":null}}""")]
    // Names are case-sensitive.
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"on"},"Rules":[]}""")]
    public void Evaluate_WhenRolloutIsMissingOrInvalid_ReturnsParseError(string? rollout)
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: rollout));

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", AnyUser),
            EvaluationErrorCode.ParseError
        );
    }

    /// <summary>The rollout types #160 converted to <c>rules</c> and removed: a stored one fails closed.</summary>
    [Theory]
    [InlineData("""{"type":"everyone","variation":"on"}""")]
    [InlineData("""{"type":"percentage","percentage":50,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off"}""")]
    public void Evaluate_WhenRolloutIsOfARemovedType_ReturnsParseError(string rollout)
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: rollout));

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "checkout", AnyUser);

        ShouldBeError(detail, EvaluationErrorCode.ParseError);
        detail.ErrorMessage.ShouldBe("The rollout needs a 'type' of 'rules'.");
    }

    [Theory]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"blue"}}""")]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":100},{"variation":"blue","weight":0}]}}"""
    )]
    // The user meets the Rule, so the Fallthrough would never be served: it is still checked.
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["admin"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"blue"}}"""
    )]
    [InlineData("""{"type":"rules","rules":[],"fallthrough":{"variation":"ON"}}""")] // Variation keys are case-sensitive
    public void Evaluate_WhenRolloutServesAVariationNotInTheMenu_ReturnsParseError(string rollout)
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: rollout));

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", new("user-1", ["admin"])),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_WhenFlagIsOffAndOffVariationIsNotInTheMenu_ReturnsParseError()
    {
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", isOn: false, offVariation: "blue")
        );

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", AnyUser),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_WhenFlagIsOnAndOffVariationIsNotInTheMenu_ReturnsParseError()
    {
        // A broken Off Variation shows up while the Flag is on, not first when someone hits the kill switch.
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", isOn: true, offVariation: "blue")
        );

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", AnyUser),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_WhenRolloutIsInvalidAndHasNoUserId_ReportsParseErrorFirst()
    {
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag(
                "checkout",
                rollout: """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"blue","weight":50}]}}"""
            )
        );

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", new(null)),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_AcceptsTheTypeDiscriminatorAfterOtherFields()
    {
        // Postgres jsonb doesn't keep key order.
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag(
                "checkout",
                rollout: """{"fallthrough":{"variation":"on"},"rules":[],"type":"rules"}"""
            )
        );

        Evaluator.Evaluate(ruleset, "checkout", AnyUser).VariationKey.ShouldBe("on");
    }

    [Fact]
    public void Evaluate_ServesTheVariationValueAsJsonText()
    {
        RulesetVariation small = new("small", VariationKind.Number, "10");
        RulesetVariation large = new("large", VariationKind.Number, "250");
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag(
                "page-size",
                rollout: Fallthrough("large"),
                offVariation: "small",
                variations: [small, large]
            )
        );

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "page-size", AnyUser);

        detail.VariationKey.ShouldBe("large");
        detail.Value.ShouldBe("250");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Evaluate_WhenASplitIsReachedOnAFlagWithoutASalt_ReturnsParseErrorInsteadOfThrowing(
        string? salt
    )
    {
        ShouldBeError(
            Evaluator.Evaluate(SplitAll("50", salt), DashboardKey, new("user-123")),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_WhenRolloutHasSeveralErrors_ReportsThemAllSeparatedBySpaces()
    {
        const string InvalidRollout =
            """{"type":"rules","rules":[{"conditions":[],"serve":{"variation":"on"}}],"fallthrough":{"split":[{"variation":"on","weight":101},{"variation":"off","weight":0}]}}""";
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: InvalidRollout));

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "checkout", AnyUser);

        detail.ErrorMessage.ShouldBe(
            "'rules[0].conditions' must hold at least one Condition. "
                + "'fallthrough.split[0].weight' must be from 0 to 100, but it is 101."
        );
    }

    [Theory]
    [InlineData("", "user-123", "A Split needs the Flag's salt, and it has none.")]
    [InlineData(TestRulesets.Salt, null, "A Split needs a user ID.")]
    public void Evaluate_WhenASplitIsReachedWithoutItsInputs_SaysWhichIsMissing(
        string salt,
        string? userId,
        string message
    )
    {
        const string SplitRollout =
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"off","weight":50}]}}""";
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", rollout: SplitRollout, salt: salt)
        );

        Evaluator.Evaluate(ruleset, "checkout", new(userId)).ErrorMessage.ShouldBe(message);
    }

    private static void ShouldBeError(EvaluationDetail detail, EvaluationErrorCode code)
    {
        detail.Reason.ShouldBe(EvaluationReason.Error);
        detail.ErrorCode.ShouldBe(code);
        detail.VariationKey.ShouldBeNull();
        detail.Value.ShouldBeNull();
        detail.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
    }
}
