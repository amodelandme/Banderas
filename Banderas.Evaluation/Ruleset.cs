namespace Banderas.Evaluation;

/// <summary>
/// Everything needed to evaluate every Flag in one Environment. Archived Flags are never in a Ruleset.
/// </summary>
/// <remarks>The Ruleset version (Phase 5, ETags and polling) isn't modelled yet.</remarks>
public sealed class Ruleset
{
    private readonly Dictionary<string, RulesetFlag> _flags;

    /// <param name="flags">The Flags, at most one per Flag Key.</param>
    /// <exception cref="ArgumentException">Two Flags share a Flag Key.</exception>
    public Ruleset(IEnumerable<RulesetFlag> flags)
    {
        ArgumentNullException.ThrowIfNull(flags);
        _flags = new Dictionary<string, RulesetFlag>(StringComparer.Ordinal);
        foreach (RulesetFlag flag in flags)
        {
            if (!_flags.TryAdd(flag.Key, flag))
            {
                throw new ArgumentException(
                    $"The Ruleset has two Flags with Key '{flag.Key}'.",
                    nameof(flags)
                );
            }
        }
    }

    /// <summary>The Flags, by Flag Key (ordinal, case-sensitive).</summary>
    public IReadOnlyDictionary<string, RulesetFlag> Flags => _flags;
}
