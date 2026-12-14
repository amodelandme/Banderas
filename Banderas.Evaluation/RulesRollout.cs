using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Banderas.Evaluation;

/// <summary>
/// An ordered list of <see cref="Rule"/>s, then a Fallthrough (spec #154, <c>rules-format.md</c>). The first
/// Rule whose Conditions all hold decides, with that Rule's index; when none does, the Fallthrough decides.
/// Serving one Variation gives Reason Targeting Match from a Rule and Default from the Fallthrough; a Split
/// gives Reason Split from either.
/// </summary>
/// <param name="Rules">The Rules, tested top to bottom. May be empty.</param>
/// <param name="Fallthrough">What a user who meets no Rule gets.</param>
public sealed record RulesRollout(
    [property: JsonPropertyName("rules")] IReadOnlyList<Rule> Rules,
    [property: JsonPropertyName("fallthrough")] Serve Fallthrough
) : Rollout
{
    /// <inheritdoc/>
    [JsonIgnore] // Not inherited from the base declaration.
    public override IReadOnlyList<VariationReference> VariationReferences =>
        [
            .. Rules.SelectMany((rule, index) => rule.Serve.References($"rules[{index}].serve")),
            .. Fallthrough.References("fallthrough"),
        ];

    private protected override bool ReportsFieldPaths => true;

    /// <summary>
    /// What a valid rollout serves to <paramref name="context"/>: the serve of the first Rule whose Conditions
    /// all hold, with that Rule's index, or else the Fallthrough, with <see langword="null"/>. A Split in the
    /// serve is resolved by the caller, which has the Flag's Key and salt.
    /// </summary>
    internal (Serve Serve, int? RuleIndex) Decide(EvaluationContext context)
    {
        for (int index = 0; index < Rules.Count; index++)
        {
            Rule rule = Rules[index];
            if (rule.Conditions.All(condition => condition.Matches(context)))
            {
                return (rule.Serve, index);
            }
        }

        return (Fallthrough, null);
    }

    private protected override IEnumerable<RolloutError> Validate()
    {
        for (int index = 0; index < Rules.Count; index++)
        {
            string path = $"rules[{index}]";
            // Not "is not { } rule" + continue: Stryker's mutants of that pattern don't compile (current-state.md).
            Rule? rule = Rules[index];
            if (rule is null)
            {
                yield return new(path, $"'{path}' must be a Rule, not null.");
                continue;
            }

            foreach (RolloutError error in rule.Validate(path))
            {
                yield return error;
            }
        }

        foreach (RolloutError error in Fallthrough.Validate("fallthrough"))
        {
            yield return error;
        }
    }
}

/// <summary>One Rule: when every Condition holds, it serves its Variation or Split.</summary>
/// <param name="Conditions">The Conditions, joined by AND. At least one.</param>
/// <param name="Serve">What a user who meets the Rule gets.</param>
public sealed record Rule(
    [property: JsonPropertyName("conditions")] IReadOnlyList<Condition> Conditions,
    [property: JsonPropertyName("serve")] Serve Serve
)
{
    internal IEnumerable<RolloutError> Validate(string path)
    {
        if (Conditions.Count == 0)
        {
            yield return new(
                $"{path}.conditions",
                $"'{path}.conditions' must hold at least one Condition."
            );
        }

        for (int index = 0; index < Conditions.Count; index++)
        {
            string conditionPath = $"{path}.conditions[{index}]";
            IEnumerable<RolloutError> errors = Conditions[index] is null
                ? [new(conditionPath, $"'{conditionPath}' must be a Condition, not null.")]
                : Conditions[index].Validate(conditionPath);
            foreach (RolloutError error in errors)
            {
                yield return error;
            }
        }

        foreach (RolloutError error in Serve.Validate($"{path}.serve"))
        {
            yield return error;
        }
    }
}

/// <summary>
/// One test of a user's Attribute. A missing Attribute makes it false, <c>notIn</c> included: an absent user
/// ID (null or empty), or an empty role list.
/// </summary>
/// <param name="Attribute"><c>userId</c> (exact, case-sensitive) or <c>roles</c> (ASCII case-insensitive).</param>
/// <param name="Operator"><c>in</c> (equals any value) or <c>notIn</c> (equals none).</param>
/// <param name="Values">The values to compare with: non-empty strings, at least one.</param>
public sealed record Condition(
    [property: JsonPropertyName("attribute")] string Attribute,
    [property: JsonPropertyName("operator")] string Operator,
    [property: JsonPropertyName("values")] IReadOnlyList<string> Values
)
{
    /// <summary>The built-in Attribute that resolves to the context's user ID.</summary>
    public const string UserIdAttribute = "userId";

    /// <summary>The built-in Attribute that resolves to the context's roles.</summary>
    public const string RolesAttribute = "roles";

    /// <summary>Matches when the Attribute equals any value.</summary>
    public const string InOperator = "in";

    /// <summary>Matches when the Attribute equals none of the values (and is present).</summary>
    public const string NotInOperator = "notIn";

    internal bool Matches(EvaluationContext context)
    {
        bool any;
        if (Attribute == UserIdAttribute)
        {
            if (string.IsNullOrEmpty(context.UserId))
            {
                return false;
            }

            any = Values.Contains(context.UserId, StringComparer.Ordinal);
        }
        else
        {
            // Validate allows only the two built-in Attributes, so this is roles.
            string[] roles = [.. context.Roles.Where(role => role is not null)];
            if (roles.Length == 0)
            {
                return false;
            }

            any = roles.Any(role => Values.Any(value => AsciiCase.Equal(value, role)));
        }

        return Operator == InOperator ? any : !any;
    }

    internal IEnumerable<RolloutError> Validate(string path)
    {
        if (Attribute is not (UserIdAttribute or RolesAttribute))
        {
            yield return new(
                $"{path}.attribute",
                $"'{path}.attribute' is '{Attribute}': it must be '{UserIdAttribute}' or '{RolesAttribute}'."
            );
        }

        if (Operator is not (InOperator or NotInOperator))
        {
            yield return new(
                $"{path}.operator",
                $"'{path}.operator' is '{Operator}': it must be '{InOperator}' or '{NotInOperator}'."
            );
        }

        if (Values.Count == 0)
        {
            yield return new($"{path}.values", $"'{path}.values' must hold at least one value.");
        }

        for (int index = 0; index < Values.Count; index++)
        {
            if (string.IsNullOrEmpty(Values[index]))
            {
                string valuePath = $"{path}.values[{index}]";
                yield return new(valuePath, $"'{valuePath}' must be a non-empty string.");
            }
        }
    }
}

/// <summary>
/// What a Rule or the Fallthrough serves: exactly one of <paramref name="Variation"/> (one Variation) or
/// <paramref name="Split"/> (a weighted Split across several).
/// </summary>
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
