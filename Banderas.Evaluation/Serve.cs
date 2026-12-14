using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Banderas.Evaluation;

/// <summary>
/// What a Rule or the Fallthrough serves: exactly one of <paramref name="Variation"/> (one Variation) or
/// <paramref name="Split"/> (a weighted Split across several).
/// </summary>
/// <remarks>
/// Both fields are optional, so an explicit JSON <c>null</c> reads the same as an absent field
/// (<c>rules-format.md</c>): <c>{"variation":"on","split":null}</c> serves <c>on</c>.
/// </remarks>
/// <param name="Variation">The Variation key served to everyone who gets here. Must be in the Flag's menu.</param>
/// <param name="Split">
/// The entries of a weighted Split, in order: at least 2, weights from 0 to 100 with at most two decimal places
/// adding up to exactly 100, no Variation twice. See <see cref="Choose"/>.
/// </param>
public sealed record Serve(
    [property: JsonPropertyName("variation")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Variation = null,
    [property: JsonPropertyName("split")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<SplitEntry>? Split = null
)
{
    /// <summary>The fewest entries in a Split.</summary>
    public const int MinSplitEntries = 2;

    /// <summary>What every Split's weights add up to: 100 percent.</summary>
    public const decimal TotalWeight = 100m;

    /// <summary>
    /// The Variation a valid Split serves to a user in <paramref name="bucket"/>: the first entry whose running
    /// total of weights, times 100, is above the Bucket (<see cref="Bucketing.IsIncluded"/>). An entry of weight
    /// 0 is never chosen, and the last running total is 100, so every Bucket from 0 to 9,999 finds an entry.
    /// </summary>
    internal string Choose(int bucket)
    {
        decimal runningTotal = 0m;
        foreach (SplitEntry entry in Split!)
        {
            runningTotal += entry.Weight;
            if (Bucketing.IsIncluded(bucket, runningTotal))
            {
                return entry.Variation;
            }
        }

        throw new UnreachableException("Rollout.Parse checked that the weights add up to 100.");
    }

    /// <summary>Every field of this serve that names a Variation, with its path.</summary>
    internal IEnumerable<VariationReference> References(string path) =>
        Split is null
            ? [new($"{path}.variation", Variation!)]
            : Split.Select(
                (entry, index) =>
                    new VariationReference($"{path}.split[{index}].variation", entry.Variation)
            );

    internal IEnumerable<RolloutError> Validate(string path)
    {
        if ((Variation is null) == (Split is null))
        {
            yield return new(
                path,
                $"'{path}' must have exactly one of 'variation' (one Variation) or 'split' (a weighted Split)."
            );
            yield break;
        }

        if (Split is null)
        {
            if (string.IsNullOrWhiteSpace(Variation))
            {
                yield return new($"{path}.variation", $"'{path}.variation' must name a Variation.");
            }

            yield break;
        }

        foreach (RolloutError error in ValidateSplit($"{path}.split"))
        {
            yield return error;
        }
    }

    private IEnumerable<RolloutError> ValidateSplit(string path)
    {
        if (Split!.Count < MinSplitEntries)
        {
            yield return new(path, $"'{path}' must hold at least {MinSplitEntries} entries.");
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        bool weightsValid = true;
        for (int index = 0; index < Split.Count; index++)
        {
            string entryPath = $"{path}[{index}]";
            SplitEntry? entry = Split[index];
            if (entry is null)
            {
                weightsValid = false;
                yield return new(entryPath, $"'{entryPath}' must be a Split entry, not null.");
                continue;
            }

            string variationPath = $"{entryPath}.variation";
            if (string.IsNullOrWhiteSpace(entry.Variation))
            {
                yield return new(variationPath, $"'{variationPath}' must name a Variation.");
            }
            else if (!seen.Add(entry.Variation))
            {
                yield return new(
                    variationPath,
                    $"'{variationPath}' repeats Variation '{entry.Variation}': each Variation appears once in a Split."
                );
            }

            string weightPath = $"{entryPath}.weight";
            if (entry.Weight is < 0m or > TotalWeight)
            {
                weightsValid = false;
                yield return new(
                    weightPath,
                    $"'{weightPath}' must be from 0 to 100, but it is {entry.Weight}."
                );
            }
            else if (decimal.Round(entry.Weight, 2) != entry.Weight)
            {
                weightsValid = false;
                yield return new(
                    weightPath,
                    $"'{weightPath}' allows at most two decimal places, but it is {entry.Weight}."
                );
            }
        }

        // The sum is reported only when every weight is valid: otherwise it repeats the error above.
        if (weightsValid)
        {
            decimal total = Split.Sum(entry => entry.Weight);
            if (total != TotalWeight)
            {
                yield return new(
                    path,
                    $"'{path}' weights must add up to exactly 100, but they add up to {total}."
                );
            }
        }
    }
}

/// <summary>One entry of a weighted Split.</summary>
/// <param name="Variation">The Variation key served to the entry's share of users. Must be in the Flag's menu.</param>
/// <param name="Weight">The entry's share, in percent: 0 to 100 with at most two decimal places.</param>
public sealed record SplitEntry(
    [property: JsonPropertyName("variation")] string Variation,
    [property: JsonPropertyName("weight")] decimal Weight
);
