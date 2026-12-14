using System.Diagnostics;

namespace Banderas.Evaluation;

/// <summary>The evaluation engine (ADR-0005). The server uses it now and the SDK will in Phase 5.</summary>
public static class Evaluator
{
    /// <summary>
    /// Evaluates one Flag for one user. Never throws for bad data: an unknown Key, a Flag that is off,
    /// or an invalid rollout each give an <see cref="EvaluationDetail"/> with the matching Reason.
    /// </summary>
    /// <remarks>
    /// Order of checks: Key not in the Ruleset (FlagNotFound); Off Variation not in the menu, whether the
    /// Flag is on or off (ParseError); Flag off (Disabled); rollout missing, invalid or serving a Variation not in the menu,
    /// or a percentage rollout on a Flag without a salt (ParseError); percentage rollout without a user ID (TargetingKeyMissing); then the rollout decides: a <c>rules</c> rollout
    /// tests its Rules top to bottom, then serves its Fallthrough. A <c>rules</c> rollout checks the salt
    /// (ParseError) and the user ID (TargetingKeyMissing) only when it reaches a Split.
    /// On every Error there is no Variation and no value: the caller applies its Default Value.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static EvaluationDetail Evaluate(
        Ruleset ruleset,
        string flagKey,
        EvaluationContext context
    )
    {
        ArgumentNullException.ThrowIfNull(ruleset);
        ArgumentNullException.ThrowIfNull(flagKey);
        ArgumentNullException.ThrowIfNull(context);

        if (!ruleset.Flags.TryGetValue(flagKey, out RulesetFlag? flag))
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.FlagNotFound,
                $"Flag '{flagKey}' isn't in the Ruleset."
            );
        }

        // Checked whether the Flag is on or off, so a broken Off Variation surfaces before the kill switch is used.
        RulesetVariation? off = FindVariation(flag, flag.OffVariation);
        if (off is null)
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.ParseError,
                $"The Off Variation '{flag.OffVariation}' isn't in the Flag's menu."
            );
        }

        if (!flag.IsOn)
        {
            return EvaluationDetail.Served(flagKey, off, EvaluationReason.Disabled);
        }

        IEnumerable<string> menu = (flag.Variations ?? [])
            .Where(v => v is not null)
            .Select(v => v.Key);
        RolloutParseResult parsed = Rollout.Parse(flag.Rollout, menu);
        if (parsed.Rollout is null)
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.ParseError,
                string.Join(" ", parsed.Errors)
            );
        }

        // The salt is part of the Flag's config: without one, Bucketing has nothing to hash.
        if (parsed.Rollout is PercentageRollout && string.IsNullOrEmpty(flag.Salt))
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.ParseError,
                "A percentage rollout needs the Flag's salt, and it has none."
            );
        }

        if (parsed.Rollout is PercentageRollout && string.IsNullOrEmpty(context.UserId))
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.TargetingKeyMissing,
                "A percentage rollout needs a user ID."
            );
        }

        if (parsed.Rollout is RulesRollout rules)
        {
            return ServeRules(flagKey, flag, rules, context);
        }

        (string variationKey, EvaluationReason reason) = parsed.Rollout switch
        {
            EveryoneRollout everyone => (everyone.Variation, EvaluationReason.Default),
            PercentageRollout percentage => Bucketing.IsIncluded(
                Bucketing.GetBucket(flag.Key, flag.Salt, context.UserId!),
                percentage.Percentage
            )
                ? (percentage.Variation, EvaluationReason.Split)
                : (percentage.Otherwise, EvaluationReason.Split),
            RolesRollout roles => roles.Matches(context.Roles)
                ? (roles.Variation, EvaluationReason.TargetingMatch)
                : (roles.Otherwise, EvaluationReason.Default),
            _ => throw new UnreachableException(
                $"Unknown rollout type {parsed.Rollout.GetType().Name}."
            ),
        };

        // Rollout.Parse checked that every Variation the rollout serves is in the menu.
        return EvaluationDetail.Served(flagKey, FindVariation(flag, variationKey)!, reason);
    }

    /// <summary>
    /// Serves a valid <c>rules</c> rollout: the serve of the Rule that decided, or the Fallthrough. A Split needs
    /// the Flag's salt (else ParseError) and the user ID (else TargetingKeyMissing), checked only when one is
    /// reached, so a user an earlier Rule serves a Variation is unaffected.
    /// </summary>
    private static EvaluationDetail ServeRules(
        string flagKey,
        RulesetFlag flag,
        RulesRollout rules,
        EvaluationContext context
    )
    {
        (Serve serve, int? ruleIndex) = rules.Decide(context);
        string variationKey;
        EvaluationReason reason;
        if (serve.Split is null)
        {
            variationKey = serve.Variation!;
            reason = ruleIndex is null ? EvaluationReason.Default : EvaluationReason.TargetingMatch;
        }
        else if (string.IsNullOrEmpty(flag.Salt))
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.ParseError,
                "A Split needs the Flag's salt, and it has none."
            );
        }
        else if (string.IsNullOrEmpty(context.UserId))
        {
            return EvaluationDetail.Failed(
                flagKey,
                EvaluationErrorCode.TargetingKeyMissing,
                "A Split needs a user ID."
            );
        }
        else
        {
            variationKey = serve.Choose(Bucketing.GetBucket(flag.Key, flag.Salt, context.UserId));
            reason = EvaluationReason.Split;
        }

        // Rollout.Parse checked that every Variation the rollout serves is in the menu.
        return EvaluationDetail.Served(
            flagKey,
            FindVariation(flag, variationKey)!,
            reason,
            ruleIndex
        );
    }

    private static RulesetVariation? FindVariation(RulesetFlag flag, string? key) =>
        flag.Variations?.FirstOrDefault(variation => variation is not null && variation.Key == key);
}
