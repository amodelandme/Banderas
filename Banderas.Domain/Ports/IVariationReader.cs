namespace Banderas.Domain.Ports;

/// <summary>
/// Tells the Domain which Variations a stored rollout serves. The Domain can't parse rollouts: only the
/// evaluation engine knows their types and fields, and the Domain doesn't reference it. So the Domain defines
/// this port and the API implements it with the engine (<c>EngineVariationReader</c>).
/// </summary>
public interface IVariationReader
{
    /// <summary>Every Variation the stored <paramref name="rollout"/> serves, with its field path.</summary>
    /// <param name="rollout">A rollout as stored: validated on write, in the engine's canonical form.</param>
    /// <exception cref="InvalidOperationException">
    /// The stored rollout doesn't parse: a broken invariant (a manual database edit, or an engine release that
    /// tightened validation without migrating stored rollouts).
    /// </exception>
    IReadOnlyList<VariationReference> ServedBy(string rollout);
}

/// <summary>One field of a config's rollout that names a Variation.</summary>
/// <param name="Field">
/// The field, named as the API names it: <c>rollout.variation</c>, <c>rollout.otherwise</c>, and later paths
/// such as <c>rollout.splits[1].variation</c>.
/// </param>
/// <param name="Variation">The Variation key the field holds.</param>
public sealed record VariationReference(string Field, string Variation);
