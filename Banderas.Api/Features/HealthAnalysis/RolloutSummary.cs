using System.Text.Json.Serialization;
using Banderas.Evaluation;

namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>
/// The structure of one rollout, as the AI health analysis sees it, in place of the rollout document (#161).
/// It keeps what the model needs to judge staleness and risk (Rule order, each Condition's Attribute and
/// operator, each serve and Split weight, the Fallthrough) and drops every Condition value: values are user IDs,
/// email domains and customer names, and no personal data goes to a third-party model. A Condition sends only
/// how many values it has, so the summary of a Rule is the same size whether it lists 5 values or 500.
/// </summary>
/// <param name="IsValid">
/// Whether the stored rollout parses and serves only Variations in the Flag's menu. An invalid rollout makes the
/// Flag evaluate to Reason Error, so the model should treat it as misconfigured. Nothing else of it is sent: an
/// invalid document's text and parse errors could hold anything.
/// </param>
/// <param name="Rules">The Rules in evaluation order. Empty when there are none or the rollout is invalid.</param>
/// <param name="Fallthrough">What a user who meets no Rule gets. <see langword="null"/> only when invalid.</param>
public sealed record RolloutSummary(
    bool IsValid,
    IReadOnlyList<RuleSummary> Rules,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        ServeSummary? Fallthrough
)
{
    /// <summary>The summary of a rollout that doesn't parse, or serves a Variation not in the menu.</summary>
    internal static RolloutSummary Invalid { get; } = new(false, [], null);

    /// <summary>
    /// Summarizes a stored rollout document for a Flag whose menu is <paramref name="variationKeys"/>. Every
    /// operator-written string that remains (Attribute names, Variation keys) goes through
    /// <paramref name="sanitizer"/>. Operators come from the format's closed list once the rollout is valid, so
    /// they are sent as they are.
    /// </summary>
    internal static RolloutSummary From(
        string json,
        IEnumerable<string> variationKeys,
        IPromptSanitizer sanitizer
    )
    {
        // Parse only ever produces a RulesRollout (Rollout's remarks); anything else counts as invalid.
        if (Rollout.Parse(json, variationKeys).Rollout is not RulesRollout rollout)
        {
            return Invalid;
        }

        return new(
            true,
            [
                .. rollout.Rules.Select(
                    (rule, index) =>
                        new RuleSummary(
                            index,
                            [
                                .. rule.Conditions.Select(condition => new ConditionSummary(
                                    sanitizer.Sanitize(condition.Attribute),
                                    condition.Operator,
                                    condition.Values.Count
                                )),
                            ],
                            ServeSummary.From(rule.Serve, sanitizer)
                        )
                ),
            ],
            ServeSummary.From(rollout.Fallthrough, sanitizer)
        );
    }
}

/// <summary>One Rule of a <see cref="RolloutSummary"/>.</summary>
/// <param name="Index">The Rule's 0-based position: the first Rule whose Conditions all hold decides.</param>
/// <param name="Conditions">The Conditions, all of which must hold.</param>
/// <param name="Serve">What a user who meets the Rule gets.</param>
public sealed record RuleSummary(
    int Index,
    IReadOnlyList<ConditionSummary> Conditions,
    ServeSummary Serve
);

/// <summary>One Condition of a <see cref="RuleSummary"/>, without its values.</summary>
/// <param name="Attribute">The Attribute tested: <c>userId</c>, <c>roles</c> or an application-defined name.</param>
/// <param name="Operator">The operator, from the format's list (<see cref="Condition.Operators"/>).</param>
/// <param name="ValueCount">How many values the Condition lists. The values themselves are never sent.</param>
public sealed record ConditionSummary(string Attribute, string Operator, int ValueCount);

/// <summary>What a Rule or the Fallthrough serves: exactly one of the two members is set.</summary>
/// <param name="Variation">The one Variation served to everyone who gets here.</param>
/// <param name="Split">The weighted Split's entries, in order.</param>
public sealed record ServeSummary(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Variation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<SplitEntrySummary>? Split
)
{
    /// <summary>
    /// Summarizes a serve of a valid rollout, where exactly one of <see cref="Serve.Variation"/> and
    /// <see cref="Serve.Split"/> is set (<see cref="Rollout.Parse(string?)"/> checked it).
    /// </summary>
    internal static ServeSummary From(Serve serve, IPromptSanitizer sanitizer) =>
        serve.Split is null
            ? new(sanitizer.Sanitize(serve.Variation!), null)
            : new(
                null,
                [
                    .. serve.Split.Select(entry => new SplitEntrySummary(
                        sanitizer.Sanitize(entry.Variation),
                        entry.Weight
                    )),
                ]
            );
}

/// <summary>One entry of a Split.</summary>
/// <param name="Variation">The Variation key.</param>
/// <param name="Weight">Its share of users in percent, 0 to 100; a Split's weights add up to 100.</param>
public sealed record SplitEntrySummary(string Variation, decimal Weight);
