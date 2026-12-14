using System.Text;
using System.Text.Json;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Evaluation;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Shared;

/// <summary>
/// The one configure operation for a Flag in an Environment (#118): every write-time rule for a config,
/// applied once, by the HTTP path (<c>FlagConfigService</c>) and the seeder alike. In <c>Shared/</c> because
/// the seeder, in <c>Infrastructure/</c>, can't reference a feature (ADR-0010).
/// </summary>
/// <remarks>
/// <para>The rollout is parsed once, by the engine (ADR-0005), and validated, never sanitized.</para>
/// <para>
/// A field the rollout's type doesn't define is rejected by the engine's own parse (ADR-0013), as every
/// <c>/api/v1</c> request rejects unknown fields, so the write and read sides apply the same rule.
/// </para>
/// </remarks>
internal static class EnvironmentConfigRules
{
    /// <summary>The error key for the Off Variation, as the request names it.</summary>
    public const string OffVariationField = "OffVariation";

    /// <summary>
    /// The error key for the rollout, as the request names it. An error inside it adds the field's path:
    /// <c>Rollout.rules[2].conditions[0].values</c>.
    /// </summary>
    public const string RolloutField = "Rollout";

    /// <summary>
    /// The largest rollout document accepted: 32 KB of UTF-8 JSON text, as sent (input security model §5).
    /// This and the limits below are the writer's, never the engine's (spec #154), so raising one later
    /// breaks no installed SDK.
    /// </summary>
    public const int MaxRolloutBytes = 32 * 1024;

    /// <summary>The most Rules in a <c>rules</c> rollout.</summary>
    public const int MaxRules = 50;

    /// <summary>The most Conditions in one Rule.</summary>
    public const int MaxConditionsPerRule = 10;

    /// <summary>The most values in one Condition.</summary>
    public const int MaxValuesPerCondition = 500;

    /// <summary>The longest string value in a Condition, in characters. Numbers and booleans have no limit.</summary>
    public const int MaxConditionValueLength = 256;

    private static readonly IReadOnlyDictionary<string, string[]> NoErrors =
        new Dictionary<string, string[]>();

    /// <summary>
    /// Checks a config against every write-time rule and, when it passes them all, applies it to
    /// <paramref name="flag"/>. Nothing changes when any rule fails.
    /// </summary>
    /// <remarks>
    /// In order: the Flag isn't archived (it takes no change, valid or not); the rollout is a JSON object of at
    /// most <see cref="MaxRolloutBytes"/> bytes that the engine accepts (no unknown field included); then, all
    /// reported together, the count and length limits and Attribute names, the Off Variation and every Variation the rollout serves
    /// being in the menu. A rollout that fails the first checks can't be measured or compared with the menu, so
    /// its errors come alone. The rollout is stored in the engine's canonical form: the same document, without
    /// formatting.
    /// </remarks>
    /// <param name="flag">The stored Flag, loaded for update.</param>
    /// <param name="environment">An Environment of the Flag's Project.</param>
    /// <param name="isOn">Whether the Flag is on in the Environment.</param>
    /// <param name="offVariation">The Off Variation's key, matched exactly and uncleaned.</param>
    /// <param name="rollout">The rollout document. <see langword="default"/> means it is missing.</param>
    /// <returns>
    /// Field errors keyed <see cref="OffVariationField"/> and <see cref="RolloutField"/>, the latter followed by
    /// the field's path within the rollout when there is one; empty when the Flag is configured.
    /// </returns>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    /// <exception cref="InvalidOperationException">The Flag has no config in the Environment (corrupted data).</exception>
    public static IReadOnlyDictionary<string, string[]> TryConfigure(
        FlagDefinition flag,
        Environment environment,
        bool isOn,
        string offVariation,
        JsonElement rollout
    )
    {
        ArgumentNullException.ThrowIfNull(flag);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(offVariation);

        flag.EnsureNotArchived();

        string? shapeError = CheckShape(rollout);
        if (shapeError is not null)
        {
            return RolloutErrors([At(string.Empty, shapeError)]);
        }

        string json = rollout.GetRawText();
        if (Encoding.UTF8.GetByteCount(json) > MaxRolloutBytes)
        {
            return RolloutErrors([
                At(string.Empty, $"'rollout' must be at most {MaxRolloutBytes} bytes of JSON."),
            ]);
        }

        RolloutParseResult parsed = Rollout.Parse(json);
        if (parsed.Rollout is null)
        {
            return RolloutErrors(parsed.FieldErrors);
        }

        string[] menu = [.. flag.Variations.Select(v => v.Key)];
        List<RolloutError> rolloutErrors =
        [
            .. CheckLimits(parsed.Rollout),
            .. parsed.Rollout.CheckMenu(menu),
        ];
        Dictionary<string, string[]> errors = RolloutErrors(rolloutErrors);
        if (!menu.Contains(offVariation, StringComparer.Ordinal))
        {
            errors[OffVariationField] =
            [
                $"The Off Variation '{offVariation}' isn't in the Flag's menu.",
            ];
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        flag.Configure(environment, isOn, offVariation, parsed.Rollout.ToJson());
        return NoErrors;
    }

    /// <summary>
    /// Why <paramref name="rollout"/> isn't even shaped like one: missing, or not a JSON object. The request
    /// validator runs this too, so a malformed body reports every field at once.
    /// </summary>
    /// <returns>The reason, or <see langword="null"/> when it is a JSON object.</returns>
    public static string? CheckShape(JsonElement rollout) =>
        rollout.ValueKind switch
        {
            JsonValueKind.Undefined => "'rollout' is required: a JSON object with a 'type'.",
            JsonValueKind.Object => null,
            _ => "'rollout' must be a JSON object with a 'type'.",
        };

    /// <summary>
    /// The write-side limits and Attribute-name rule of a <c>rules</c> rollout, each at the path of the field that breaks it. The
    /// engine has already checked the structure, so every list and value here is present.
    /// </summary>
    private static IEnumerable<RolloutError> CheckLimits(Rollout rollout)
    {
        if (rollout is not RulesRollout rules)
        {
            yield break;
        }

        if (rules.Rules.Count > MaxRules)
        {
            yield return At("rules", $"'rules' must hold at most {MaxRules} Rules.");
        }

        for (int r = 0; r < rules.Rules.Count; r++)
        {
            Rule rule = rules.Rules[r];
            if (rule.Conditions.Count > MaxConditionsPerRule)
            {
                yield return At(
                    $"rules[{r}].conditions",
                    $"'rules[{r}].conditions' must hold at most {MaxConditionsPerRule} Conditions."
                );
            }

            for (int c = 0; c < rule.Conditions.Count; c++)
            {
                Condition condition = rule.Conditions[c];
                string conditionPath = $"rules[{r}].conditions[{c}]";
                if (!AttributeNameRules.IsValid(condition.Attribute))
                {
                    yield return At(
                        $"{conditionPath}.attribute",
                        $"'{conditionPath}.attribute' must be {AttributeNameRules.Description}."
                    );
                }

                string path = $"{conditionPath}.values";
                IReadOnlyList<AttributeValue> values = condition.Values;
                if (values.Count > MaxValuesPerCondition)
                {
                    yield return At(
                        path,
                        $"'{path}' must hold at most {MaxValuesPerCondition} values."
                    );
                }

                for (int v = 0; v < values.Count; v++)
                {
                    if (values[v].StringValue is { Length: > MaxConditionValueLength })
                    {
                        yield return At(
                            $"{path}[{v}]",
                            $"'{path}[{v}]' must be at most {MaxConditionValueLength} characters."
                        );
                    }
                }
            }
        }
    }

    private static RolloutError At(string path, string message) => new(path, message);

    /// <summary>
    /// Rollout errors grouped by key: <see cref="RolloutField"/>, then <c>.</c> and the field's path when the
    /// error has one.
    /// </summary>
    private static Dictionary<string, string[]> RolloutErrors(IEnumerable<RolloutError> errors) =>
        errors
            .GroupBy(
                error => error.Path.Length == 0 ? RolloutField : $"{RolloutField}.{error.Path}",
                StringComparer.Ordinal
            )
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Message).ToArray(),
                StringComparer.Ordinal
            );
}
