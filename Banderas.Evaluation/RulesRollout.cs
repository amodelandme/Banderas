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
