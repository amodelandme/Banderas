namespace Banderas.Domain.ValueObjects;

/// <summary>One place a config uses a Variation key: which Environment, which field, which key.</summary>
/// <param name="Environment">The Environment key.</param>
/// <param name="Field">
/// The config field, named as the API names it: <c>offVariation</c>, <c>rollout.variation</c> or
/// <c>rollout.otherwise</c>.
/// </param>
/// <param name="Variation">The Variation key the field holds.</param>
public sealed record VariationUsage(string Environment, string Field, string Variation);
