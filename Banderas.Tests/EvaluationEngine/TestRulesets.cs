using Banderas.Evaluation;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>Builds engine Rulesets for tests. Defaults: a Boolean menu (on/off), turned on, everyone gets "on".</summary>
internal static class TestRulesets
{
    public const string Salt = "0123456789abcdef0123456789abcdef";

    public static readonly RulesetVariation On = new("on", VariationKind.Boolean, "true");
    public static readonly RulesetVariation Off = new("off", VariationKind.Boolean, "false");

    public static Ruleset With(params RulesetFlag[] flags) => new(flags);

    public static RulesetFlag Flag(
        string key,
        string? rollout = """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""",
        bool isOn = true,
        string offVariation = "off",
        IReadOnlyList<RulesetVariation>? variations = null,
        string salt = Salt
    ) => new(key, variations ?? [On, Off], salt, isOn, offVariation, rollout);
}
