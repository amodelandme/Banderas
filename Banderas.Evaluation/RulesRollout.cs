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
/// One test of a user's Attribute (<c>rules-format.md</c>). A missing Attribute, or one of another type than
/// the values, makes it false, <c>notIn</c> included: there is no coercion, and neither is ever an error.
/// </summary>
/// <param name="Attribute">
/// The Attribute's name, case-sensitive: <c>userId</c> (the user ID), <c>roles</c> (the user's roles, ASCII
/// case-insensitive) or the name of one of the context's <see cref="EvaluationContext.Attributes"/>.
/// </param>
/// <param name="Operator">
/// <c>in</c> or <c>notIn</c> (strings, numbers or booleans, all of one type); <c>startsWith</c>,
/// <c>endsWith</c> or <c>contains</c> (strings, any of which matches); <c>greaterThan</c>,
/// <c>greaterThanOrEqual</c>, <c>lessThan</c> or <c>lessThanOrEqual</c> (exactly one number). <c>roles</c>
/// allows only <c>in</c> and <c>notIn</c>, with strings.
/// </param>
/// <param name="Values">The values to compare with, at least one. No string is empty.</param>
public sealed record Condition(
    [property: JsonPropertyName("attribute")] string Attribute,
    [property: JsonPropertyName("operator")] string Operator,
    [property: JsonPropertyName("values")] IReadOnlyList<AttributeValue> Values
)
{
    /// <summary>The built-in Attribute that resolves to the context's user ID.</summary>
    public const string UserIdAttribute = "userId";

    /// <summary>The built-in Attribute that resolves to the context's roles.</summary>
    public const string RolesAttribute = "roles";

    /// <summary>Matches when the Attribute equals any value.</summary>
    public const string InOperator = "in";

    /// <summary>Matches when the Attribute equals none of the values (and is present, with their type).</summary>
    public const string NotInOperator = "notIn";

    /// <summary>Matches when the string Attribute starts with any value.</summary>
    public const string StartsWithOperator = "startsWith";

    /// <summary>Matches when the string Attribute ends with any value.</summary>
    public const string EndsWithOperator = "endsWith";

    /// <summary>Matches when the string Attribute contains any value.</summary>
    public const string ContainsOperator = "contains";

    /// <summary>Matches when the number Attribute is greater than the value.</summary>
    public const string GreaterThanOperator = "greaterThan";

    /// <summary>Matches when the number Attribute is greater than or equal to the value.</summary>
    public const string GreaterThanOrEqualOperator = "greaterThanOrEqual";

    /// <summary>Matches when the number Attribute is less than the value.</summary>
    public const string LessThanOperator = "lessThan";

    /// <summary>Matches when the number Attribute is less than or equal to the value.</summary>
    public const string LessThanOrEqualOperator = "lessThanOrEqual";

    /// <summary>Every operator, in the order the format lists them.</summary>
    public static IReadOnlyList<string> Operators { get; } =
    [
        InOperator,
        NotInOperator,
        StartsWithOperator,
        EndsWithOperator,
        ContainsOperator,
        GreaterThanOperator,
        GreaterThanOrEqualOperator,
        LessThanOperator,
        LessThanOrEqualOperator,
    ];

    private static readonly string OperatorList = string.Join(
        ", ",
        Operators.Select(op => $"'{op}'")
    );

    internal bool Matches(EvaluationContext context)
    {
        if (Attribute == RolesAttribute)
        {
            return MatchesRoles(context.Roles);
        }

        AttributeValue? actual = Resolve(context);
        if (actual is null)
        {
            return false;
        }

        string? text = actual.StringValue;
        decimal? number = actual.NumberValue;
        return Operator switch
        {
            // Validate checked that the values share one type, so Values[0] stands for all of them.
            InOperator => actual.Kind == Values[0].Kind && Values.Contains(actual),
            NotInOperator => actual.Kind == Values[0].Kind && !Values.Contains(actual),
            StartsWithOperator => text is not null
                && Values.Any(value =>
                    text.StartsWith(value.StringValue!, StringComparison.Ordinal)
                ),
            EndsWithOperator => text is not null
                && Values.Any(value => text.EndsWith(value.StringValue!, StringComparison.Ordinal)),
            ContainsOperator => text is not null
                && Values.Any(value => text.Contains(value.StringValue!, StringComparison.Ordinal)),
            GreaterThanOperator => number > Values[0].NumberValue,
            GreaterThanOrEqualOperator => number >= Values[0].NumberValue,
            LessThanOperator => number < Values[0].NumberValue,
            LessThanOrEqualOperator => number <= Values[0].NumberValue,
            _ => throw new UnreachableException($"Rollout.Parse rejects operator '{Operator}'."),
        };
    }

    /// <summary>
    /// The Attribute's value in <paramref name="context"/>, or <see langword="null"/> when it is missing: a
    /// user ID that is absent or empty, or a name the context's Attributes don't hold.
    /// </summary>
    private AttributeValue? Resolve(EvaluationContext context)
    {
        if (Attribute == UserIdAttribute)
        {
            return string.IsNullOrEmpty(context.UserId)
                ? null
                : AttributeValue.FromString(context.UserId);
        }

        return context.Attributes.GetValueOrDefault(Attribute);
    }

    /// <summary><c>in</c>: any role is listed; <c>notIn</c>: none is. False for an empty role list.</summary>
    private bool MatchesRoles(IReadOnlyList<string> userRoles)
    {
        string[] roles = [.. userRoles.Where(role => role is not null)];
        if (roles.Length == 0)
        {
            return false;
        }

        bool any = roles.Any(role =>
            Values.Any(value => AsciiCase.Equal(value.StringValue!, role))
        );
        return Operator == InOperator ? any : !any;
    }

    internal IEnumerable<RolloutError> Validate(string path)
    {
        string attributePath = $"{path}.attribute";
        string operatorPath = $"{path}.operator";
        string valuesPath = $"{path}.values";

        if (Attribute.Length == 0)
        {
            yield return new(attributePath, $"'{attributePath}' must name an Attribute.");
        }

        bool known = Operators.Contains(Operator, StringComparer.Ordinal);
        if (!known)
        {
            yield return new(
                operatorPath,
                $"'{operatorPath}' is '{Operator}': it must be one of {OperatorList}."
            );
        }
        else if (Attribute == RolesAttribute && Operator is not (InOperator or NotInOperator))
        {
            yield return new(
                operatorPath,
                $"'{operatorPath}' is '{Operator}': '{RolesAttribute}' allows only '{InOperator}' and '{NotInOperator}'."
            );
        }

        if (Values.Count == 0)
        {
            yield return new(valuesPath, $"'{valuesPath}' must hold at least one value.");
            yield break;
        }

        foreach (RolloutError error in ValidateValues(valuesPath, known))
        {
            yield return error;
        }
    }

    /// <summary>
    /// Each value on its own (not null; a string not empty; the type the operator compares), then the list as a
    /// whole: one type for <c>in</c> / <c>notIn</c>, exactly one value for a comparison.
    /// </summary>
    private IEnumerable<RolloutError> ValidateValues(string path, bool knownOperator)
    {
        bool comparison =
            Operator
            is GreaterThanOperator
                or GreaterThanOrEqualOperator
                or LessThanOperator
                or LessThanOrEqualOperator;
        AttributeValueKind? required =
            Attribute == RolesAttribute
                ? AttributeValueKind.String
                : Operator switch
                {
                    StartsWithOperator or EndsWithOperator or ContainsOperator =>
                        AttributeValueKind.String,
                    _ when comparison => AttributeValueKind.Number,
                    _ => null,
                };

        bool allPresent = true;
        for (int index = 0; index < Values.Count; index++)
        {
            string valuePath = $"{path}[{index}]";
            AttributeValue? value = Values[index];
            if (value is null)
            {
                allPresent = false;
                yield return new(
                    valuePath,
                    $"'{valuePath}' must be a string, a number or a boolean, not null."
                );
            }
            else if (value.StringValue is { Length: 0 })
            {
                yield return new(valuePath, $"'{valuePath}' must be a non-empty string.");
            }
            // Not "required is { } kind": Stryker's mutants of that pattern don't compile (current-state.md).
            else if (knownOperator && required is not null && value.Kind != required)
            {
                yield return new(valuePath, WrongTypeMessage(valuePath, required.Value));
            }
        }

        if (!knownOperator)
        {
            yield break;
        }

        if (comparison && Values.Count != 1)
        {
            yield return new(
                path,
                $"'{path}' must hold exactly one number: '{Operator}' compares with one value."
            );
        }
        else if (
            allPresent
            && required is null
            && Values.Any(value => value.Kind != Values[0].Kind)
        )
        {
            yield return new(
                path,
                $"'{path}' must all be of one type: strings, numbers or booleans."
            );
        }
    }

    private string WrongTypeMessage(string path, AttributeValueKind kind) =>
        Attribute == RolesAttribute ? $"'{path}' must be a string: '{RolesAttribute}' are strings."
        : kind == AttributeValueKind.String
            ? $"'{path}' must be a string: '{Operator}' compares strings."
        : $"'{path}' must be a number: '{Operator}' compares numbers.";
}
