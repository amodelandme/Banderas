using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The invariants of a Flag's ordered Variation menu: 1–20 entries, one <see cref="VariationKind"/>,
/// case-insensitively unique keys and ordinally unique values.
/// </summary>
internal static class VariationMenu
{
    /// <summary>The most Variations a menu may hold.</summary>
    internal const int MaxCount = 20;

    /// <exception cref="FlagDomainException">The menu breaks an invariant.</exception>
    internal static void EnsureValid(IReadOnlyList<Variation> variations)
    {
        ArgumentNullException.ThrowIfNull(variations);

        if (variations.Count == 0)
            throw new FlagDomainException("Flag must declare at least one variation.");

        if (variations.Count > MaxCount)
            throw new FlagDomainException(
                $"Flag may not declare more than {MaxCount} variations (was {variations.Count})."
            );

        VariationKind expectedKind = variations[0].Kind;
        foreach (Variation v in variations)
        {
            if (v.Kind != expectedKind)
                throw new FlagDomainException(
                    $"All variations must share the same Kind (found {expectedKind} and {v.Kind})."
                );
        }

        HashSet<string> seenKeys = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenValues = new(StringComparer.Ordinal);

        foreach (Variation v in variations)
        {
            if (!seenKeys.Add(v.Key))
                throw new FlagDomainException(
                    $"Variation key '{v.Key}' is duplicated (case-insensitive)."
                );

            if (!seenValues.Add(v.Value))
                throw new FlagDomainException(
                    $"Variation value '{v.Value}' is duplicated within the menu."
                );
        }
    }
}
