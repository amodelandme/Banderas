using System.Diagnostics.CodeAnalysis;

namespace Banderas.Evaluation;

/// <summary>The kind of value a Variation carries. One Flag's Variations all share one kind.</summary>
/// <remarks>CA1720 is suppressed: the member names are the wire contract, as in the Domain's enum.</remarks>
[SuppressMessage(
    "Naming",
    "CA1720:Identifier contains type name",
    Justification = "Names are the wire contract for variation kinds."
)]
public enum VariationKind
{
    Boolean,
    String,
    Number,
    Json,
}

/// <summary>One entry in a Flag's Variation menu, as the engine sees it.</summary>
/// <param name="Key">The Variation key that rollouts and the Off Variation refer to.</param>
/// <param name="Kind">The kind of <paramref name="Value"/>.</param>
/// <param name="Value">The value as JSON text, for example <c>true</c>, <c>42</c> or <c>"blue"</c>.</param>
public sealed record RulesetVariation(string Key, VariationKind Kind, string Value);
