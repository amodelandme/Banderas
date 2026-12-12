using Banderas.Domain.Ports;
using Banderas.Evaluation;
using DomainVariationReference = Banderas.Domain.Ports.VariationReference;

namespace Banderas.Api.Shared;

/// <summary>
/// The Domain's <see cref="IVariationReader"/>, answered by the engine: the Variations a stored rollout serves
/// come from <see cref="Rollout.VariationReferences"/>, so no one keeps a copy of the rollout types' fields.
/// Stateless, so it has no DI registration: use <see cref="Instance"/>.
/// </summary>
internal sealed class EngineVariationReader : IVariationReader
{
    /// <summary>The only instance.</summary>
    public static readonly EngineVariationReader Instance = new();

    private EngineVariationReader() { }

    /// <inheritdoc/>
    /// <remarks>Each path gets the <c>rollout.</c> prefix: the field as the config's API names it.</remarks>
    public IReadOnlyList<DomainVariationReference> ServedBy(string rollout)
    {
        RolloutParseResult result = Rollout.Parse(rollout);
        if (result.Rollout is null)
        {
            throw new InvalidOperationException(
                "A stored rollout doesn't parse, so the data is corrupted or the engine tightened its "
                    + "validation without migrating stored rollouts: "
                    + string.Join(" ", result.Errors)
            );
        }

        return
        [
            .. result.Rollout.VariationReferences.Select(reference => new DomainVariationReference(
                $"rollout.{reference.Path}",
                reference.Key
            )),
        ];
    }
}
