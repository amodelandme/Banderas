namespace Banderas.Domain.ValueObjects;

/// <summary>One place a config uses a Variation key: which Environment, which field, which key.</summary>
/// <param name="Environment">The Environment key.</param>
/// <param name="Field">
/// The config field, named as the API names it: <c>offVariation</c>, or a rollout field such as
/// <c>rollout.fallthrough.variation</c> or <c>rollout.rules[1].serve.split[0].variation</c> (see <see cref="Ports.VariationReference"/>).
/// </param>
/// <param name="Variation">The Variation key the field holds.</param>
public sealed record VariationUsage(string Environment, string Field, string Variation);
