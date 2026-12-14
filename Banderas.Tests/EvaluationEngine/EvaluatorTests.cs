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

    [Fact]
    public void Evaluate_WhenRolloutIsEveryone_ServesItsVariationWithReasonDefault()
    {
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag("checkout", rollout: """{"type":"everyone","variation":"on"}""")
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

    private static Ruleset Percentage(string percentage) =>
        TestRulesets.With(
            TestRulesets.Flag(
                DashboardKey,
                rollout: $$"""{"type":"percentage","percentage":{{percentage}},"variation":"on","otherwise":"off"}""",
                salt: DashboardSalt
            )
        );

    [Theory]
    [InlineData("90.29")] // threshold 9,029: Bucket 9,028 is below it
    [InlineData("100")]
    public void Evaluate_WhenPercentageIncludesUser_ServesVariationWithReasonSplit(
        string percentage
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(
            Percentage(percentage),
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
    public void Evaluate_WhenPercentageExcludesUser_ServesOtherwiseWithReasonSplit(
        string percentage
    )
    {
        EvaluationDetail detail = Evaluator.Evaluate(
            Percentage(percentage),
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
        Ruleset ruleset = Percentage("50");

        Evaluator.Evaluate(ruleset, DashboardKey, new("alice")).VariationKey.ShouldBe("off");
        Evaluator.Evaluate(ruleset, DashboardKey, new("  alice  ")).VariationKey.ShouldBe("on");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Evaluate_WhenPercentageRolloutHasNoUserId_ReturnsTargetingKeyMissing(string? userId)
    {
        EvaluationDetail detail = Evaluator.Evaluate(Percentage("50"), DashboardKey, new(userId));

        ShouldBeError(detail, EvaluationErrorCode.TargetingKeyMissing);
    }

    [Fact]
    public void Evaluate_WhenNonPercentageRolloutHasNoUserId_StillEvaluates()
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout"));

        Evaluator
            .Evaluate(ruleset, "checkout", new(null))
            .Reason.ShouldBe(EvaluationReason.Default);
    }

    private static Ruleset Roles(string roles = """["admin","beta-tester"]""") =>
        TestRulesets.With(
            TestRulesets.Flag(
                "checkout",
                rollout: $$"""{"type":"roles","roles":{{roles}},"variation":"on","otherwise":"off"}"""
            )
        );

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("Beta-Tester")]
    public void Evaluate_WhenUserHasAListedRole_ServesVariationWithReasonTargetingMatch(string role)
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
        );
    }

    // Roles fold ASCII letters only, so every SDK language reproduces the match exactly (#156).
    [Theory]
    [InlineData("admin", "Admin")]
    [InlineData("zone", "ZONE")] // both ends of A–Z fold
    [InlineData("équipe", "équipe")]
    [InlineData("ÉQUIPE", "Équipe")]
    [InlineData("Admin-Ä", "admin-Ä")]
    public void Evaluate_WhenRolesDifferOnlyInAsciiCase_ServesVariationWithReasonTargetingMatch(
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
    [InlineData("kelvin", "\u212Aelvin")] // Kelvin sign, which OrdinalIgnoreCase folds to 'k'
    public void Evaluate_WhenRolesDifferInNonAsciiCase_ServesOtherwiseWithReasonDefault(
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
    public void Evaluate_WhenUserHasNoListedRole_ServesOtherwiseWithReasonDefault(string role)
    {
        EvaluationDetail detail = Evaluator.Evaluate(Roles(), "checkout", new("user-1", [role]));

        detail.ShouldBe(
            new EvaluationDetail("checkout", "off", "false", EvaluationReason.Default, null, null)
        );
    }

    [Fact]
    public void Evaluate_WhenUserHasNoRoles_ServesOtherwiseWithReasonDefault()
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
    [InlineData("""{"variation":"on"}""")] // no type
    [InlineData("""{"type":"weighted","variation":"on"}""")] // unknown type
    [InlineData("""{"type":"everyone"}""")] // missing field
    [InlineData("""{"type":"everyone","variation":""}""")]
    [InlineData("""{"type":"everyone","variation":42}""")]
    [InlineData("""{"type":"percentage","percentage":100.01,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","percentage":-1,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","percentage":12.345,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","percentage":"50","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"percentage","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":[],"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":[""],"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":["admin"],"variation":"on"}""")]
    // An unknown field fails closed (ADR-0013): an older reader never guesses past a newer field.
    [InlineData("""{"type":"everyone","variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"everyone","variation":"on","bucketBy":"country"}""")]
    [InlineData(
        """{"type":"percentage","percentage":50,"variation":"on","otherwise":"off","x":1}"""
    )]
    [InlineData(
        """{"type":"roles","roles":["admin"],"variation":"on","otherwise":"off","x":null}"""
    )]
    [InlineData("""{"variation":"on","type":"everyone","Variation":"on"}""")] // names are case-sensitive
    public void Evaluate_WhenRolloutIsMissingOrInvalid_ReturnsParseError(string? rollout)
    {
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: rollout));

        ShouldBeError(
            Evaluator.Evaluate(ruleset, "checkout", AnyUser),
            EvaluationErrorCode.ParseError
        );
    }

    [Theory]
    [InlineData("""{"type":"everyone","variation":"blue"}""")]
    [InlineData("""{"type":"percentage","percentage":100,"variation":"on","otherwise":"blue"}""")]
    // The user matches, so "otherwise" would never be served: it is still checked.
    [InlineData("""{"type":"roles","roles":["admin"],"variation":"on","otherwise":"blue"}""")]
    [InlineData("""{"type":"everyone","variation":"ON"}""")] // Variation keys are case-sensitive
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
                rollout: """{"type":"percentage","percentage":50,"variation":"on","otherwise":"blue"}"""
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
            TestRulesets.Flag("checkout", rollout: """{"variation":"on","type":"everyone"}""")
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
                rollout: """{"type":"everyone","variation":"large"}""",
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
    public void Evaluate_WhenPercentageFlagHasNoSalt_ReturnsParseErrorInsteadOfThrowing(
        string? salt
    )
    {
        Ruleset ruleset = TestRulesets.With(
            TestRulesets.Flag(
                DashboardKey,
                rollout: """{"type":"percentage","percentage":50,"variation":"on","otherwise":"off"}""",
                salt: salt!
            )
        );

        ShouldBeError(
            Evaluator.Evaluate(ruleset, DashboardKey, new("user-123")),
            EvaluationErrorCode.ParseError
        );
    }

    [Fact]
    public void Evaluate_WhenRolloutHasSeveralErrors_ReportsThemAllSeparatedBySpaces()
    {
        const string InvalidRollout =
            """{"type":"percentage","percentage":101,"variation":"","otherwise":"off"}""";
        Ruleset ruleset = TestRulesets.With(TestRulesets.Flag("checkout", rollout: InvalidRollout));

        EvaluationDetail detail = Evaluator.Evaluate(ruleset, "checkout", AnyUser);

        detail.ErrorMessage.ShouldBe(
            "'percentage' must be from 0 to 100, but it is 101. 'variation' must name a Variation."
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
