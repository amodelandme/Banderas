namespace Banderas.Evaluation;

/// <summary>Why an Evaluation gave its result. Matches the OpenFeature vocabulary (ADR-0004).</summary>
public enum EvaluationReason
{
    /// <summary>The Flag is turned off: its Off Variation was served.</summary>
    Disabled,

    /// <summary>A Split chose the Variation, in a Rule or in the Fallthrough.</summary>
    Split,

    /// <summary>A Rule the user met served its Variation.</summary>
    TargetingMatch,

    /// <summary>
    /// The user met no Rule, and the Fallthrough served its Variation.
    /// </summary>
    Default,

    /// <summary>The Flag couldn't be evaluated. No Variation is served: the caller uses its Default Value.</summary>
    Error,
}

/// <summary>Why an Evaluation ended in Reason Error. Matches the OpenFeature vocabulary (ADR-0004).</summary>
public enum EvaluationErrorCode
{
    /// <summary>The Flag Key isn't in the Ruleset (archived Flags never are).</summary>
    FlagNotFound,

    /// <summary>The rollout is missing or invalid, or it or the Off Variation names a Variation not in the menu.</summary>
    ParseError,

    /// <summary>A Split was reached and the context has no user ID to bucket.</summary>
    TargetingKeyMissing,
}

/// <summary>The full outcome of an Evaluation.</summary>
/// <param name="FlagKey">The Flag Key that was evaluated.</param>
/// <param name="VariationKey">The Variation served, or <see langword="null"/> on Reason Error.</param>
/// <param name="Value">The served Variation's value as JSON text, or <see langword="null"/> on Reason Error.</param>
/// <param name="Reason">Why the Evaluation gave this result.</param>
/// <param name="ErrorCode">Set only on Reason Error.</param>
/// <param name="ErrorMessage">A human-readable explanation, set only on Reason Error.</param>
public sealed record EvaluationDetail(
    string FlagKey,
    string? VariationKey,
    string? Value,
    EvaluationReason Reason,
    EvaluationErrorCode? ErrorCode,
    string? ErrorMessage
)
{
    /// <summary>
    /// The 0-based position of the Rule that decided, in a <c>rules</c> rollout. <see langword="null"/> when
    /// no Rule decided: the Fallthrough, any other rollout type, a Flag that is off, or Reason Error.
    /// </summary>
    public int? RuleIndex { get; init; }

    internal static EvaluationDetail Served(
        string flagKey,
        RulesetVariation variation,
        EvaluationReason reason,
        int? ruleIndex = null
    ) => new(flagKey, variation.Key, variation.Value, reason, null, null) { RuleIndex = ruleIndex };

    internal static EvaluationDetail Failed(
        string flagKey,
        EvaluationErrorCode code,
        string message
    ) => new(flagKey, null, null, EvaluationReason.Error, code, message);
}
