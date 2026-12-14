using System.Text.Json;
using System.Text.Json.Serialization;
using Banderas.Evaluation;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// Who to evaluate a Flag for. The values reach the engine exactly as sent: a value with leading or
/// trailing whitespace or control characters is rejected with 400, never silently cleaned, so the server
/// and every SDK hash identical bytes. There is no <c>defaultValue</c>: on Reason Error the caller applies
/// its own.
/// </summary>
/// <param name="UserId">
/// The user ID (the OpenFeature targeting key), at most 256 characters. Optional, but a percentage
/// rollout without one gives Reason Error with error code <c>TargetingKeyMissing</c>.
/// </param>
/// <param name="Roles">
/// Optional. The user's roles, at most 50, each 1–100 characters. A <c>roles</c> rollout or Condition matches
/// them ASCII case-insensitively: <c>Admin</c> matches <c>admin</c>, but <c>É</c> doesn't match <c>é</c>.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EvaluateFlagRequest(string? UserId = null, IReadOnlyList<string>? Roles = null)
{
    /// <summary>
    /// Optional. The user's other Attributes, which Rules test by name: at most 50, each a string (at most 256
    /// characters), a number or a boolean. Names are case-sensitive, 1–100 characters: a letter or <c>_</c>,
    /// then letters, digits, <c>_</c>, <c>.</c> or <c>-</c>. <c>userId</c> and <c>roles</c> aren't allowed
    /// here: send them as the top-level fields. Numbers compare as exact decimals, so they must fit one. A
    /// <c>null</c>, array or object value is a 400, as is a string with leading or trailing whitespace or
    /// control characters (rejected, never cleaned).
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? Attributes { get; init; }
}

/// <summary>The Evaluation Detail: what was served and why.</summary>
/// <param name="FlagKey">The Flag Key that was evaluated.</param>
/// <param name="VariationKey">The Variation served, or <see langword="null"/> on Reason Error.</param>
/// <param name="Value">
/// The served Variation's value as real JSON (boolean, number, string, object or array), or
/// <see langword="null"/> on Reason Error.
/// </param>
/// <param name="Reason">
/// Why: <c>Disabled</c>, <c>Split</c>, <c>TargetingMatch</c> (a Rule the user met, or a listed role, decided),
/// <c>Default</c> (the Fallthrough, or a rollout's default path) or <c>Error</c>.
/// </param>
/// <param name="ErrorCode">
/// Set only on Reason Error: <c>ParseError</c> or <c>TargetingKeyMissing</c>. (<c>FlagNotFound</c> is a 404.)
/// </param>
/// <param name="ErrorMessage">A human-readable explanation, set only on Reason Error.</param>
public sealed record FlagEvaluationResponse(
    string FlagKey,
    string? VariationKey,
    JsonElement? Value,
    EvaluationReason Reason,
    EvaluationErrorCode? ErrorCode,
    string? ErrorMessage
)
{
    /// <summary>
    /// The 0-based position of the Rule that decided, in a <c>rules</c> rollout, or <see langword="null"/>: the
    /// Fallthrough decided, the rollout has no Rules, the Flag is off, or Reason Error.
    /// </summary>
    public int? RuleIndex { get; init; }
}
