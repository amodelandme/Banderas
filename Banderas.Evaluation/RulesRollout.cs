using System.Text.Json.Serialization;

namespace Banderas.Evaluation;

/// <summary>
/// An ordered list of <see cref="Rule"/>s, then a Fallthrough (spec #154, <c>rules-format.md</c>). The first
/// Rule whose Conditions all hold serves its Variation, with Reason Targeting Match and that Rule's index;
/// when none does, the Fallthrough serves its Variation, with Reason Default.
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
            .. Rules.Select(
                (rule, index) =>
                    new VariationReference($"rules[{index}].serve.variation", rule.Serve.Variation)
            ),
            new("fallthrough.variation", Fallthrough.Variation),
        ];

    /// <summary>
    /// The Variation a valid rollout serves to <paramref name="context"/>, why, and the index of the Rule that
    /// decided (<see langword="null"/> for the Fallthrough).
    /// </summary>
    internal (string Variation, EvaluationReason Reason, int? RuleIndex) Decide(
        EvaluationContext context
    )
    {
        for (int index = 0; index < Rules.Count; index++)
        {
            Rule rule = Rules[index];
            if (rule.Conditions.All(condition => condition.Matches(context)))
            {
                return (rule.Serve.Variation, EvaluationReason.TargetingMatch, index);
            }
        }

        return (Fallthrough.Variation, EvaluationReason.Default, null);
    }

    private protected override IEnumerable<RolloutError> Validate()
    {
        for (int index = 0; index < Rules.Count; index++)
        {
            string path = $"rules[{index}]";
            if (Rules[index] is not { } rule)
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

/// <summary>One Rule: when every Condition holds, it serves its Variation.</summary>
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
            if (Conditions[index] is not { } condition)
            {
                yield return new(
                    conditionPath,
                    $"'{conditionPath}' must be a Condition, not null."
                );
                continue;
            }

            foreach (RolloutError error in condition.Validate(conditionPath))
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

/// <summary>What a Rule or the Fallthrough serves: one Variation.</summary>
/// <param name="Variation">The Variation key served. Must be in the Flag's menu.</param>
public sealed record Serve([property: JsonPropertyName("variation")] string Variation)
{
    internal IEnumerable<RolloutError> Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(Variation))
        {
            yield return new($"{path}.variation", $"'{path}.variation' must name a Variation.");
        }
    }
}
