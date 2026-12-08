namespace Banderas.Evaluation;

/// <summary>Everything the engine needs to evaluate one Flag in one Environment.</summary>
/// <param name="Key">The Flag Key.</param>
/// <param name="Variations">The Variation menu, in order.</param>
/// <param name="Salt">The Flag's salt (32 lowercase hex characters), an input to <see cref="Bucketing"/>.</param>
/// <param name="IsOn">Whether the Flag is turned on in this Environment.</param>
/// <param name="OffVariation">The key of the Variation served while the Flag is off.</param>
/// <param name="Rollout">
/// The rollout document as JSON text (see <c>Rollout</c>). The engine parses and
/// validates it on every evaluation, so a missing or invalid document gives Reason Error, never an exception.
/// </param>
public sealed record RulesetFlag(
    string Key,
    IReadOnlyList<RulesetVariation> Variations,
    string Salt,
    bool IsOn,
    string OffVariation,
    string? Rollout
);
