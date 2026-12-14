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

    /// <summary>The error key for the rollout, as the request names it.</summary>
    public const string RolloutField = "Rollout";

    /// <summary>
    /// The longest rollout document accepted, in characters of its JSON text: the same cap as the strategy
    /// config it replaced (input security model §5). It also bounds the number of roles.
    /// </summary>
    public const int MaxRolloutLength = 2000;

    private static readonly IReadOnlyDictionary<string, string[]> NoErrors =
        new Dictionary<string, string[]>();

    /// <summary>
    /// Checks a config against every write-time rule and, when it passes them all, applies it to
    /// <paramref name="flag"/>. Nothing changes when any rule fails.
    /// </summary>
    /// <remarks>
    /// In order: the Flag isn't archived (it takes no change, valid or not); the rollout is a JSON object of at
    /// most <see cref="MaxRolloutLength"/> characters that the engine accepts (no unknown field included);
    /// then the Off Variation and every Variation the rollout serves are in the menu. A rollout that fails the
    /// first checks can't be compared with the menu, so its errors come alone. The rollout is stored in the
    /// engine's canonical form: the same document, without formatting.
    /// </remarks>
    /// <param name="flag">The stored Flag, loaded for update.</param>
    /// <param name="environment">An Environment of the Flag's Project.</param>
    /// <param name="isOn">Whether the Flag is on in the Environment.</param>
    /// <param name="offVariation">The Off Variation's key, matched exactly and uncleaned.</param>
    /// <param name="rollout">The rollout document. <see langword="default"/> means it is missing.</param>
    /// <returns>
    /// Field errors keyed <see cref="OffVariationField"/> and <see cref="RolloutField"/>; empty when the Flag is
    /// configured.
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
            return RolloutErrors([shapeError]);
        }

        string json = rollout.GetRawText();
        if (json.Length > MaxRolloutLength)
        {
            return RolloutErrors([
                $"'rollout' must be at most {MaxRolloutLength} characters of JSON.",
            ]);
        }

        RolloutParseResult parsed = Rollout.Parse(json);
        if (parsed.Rollout is null)
        {
            return RolloutErrors(parsed.Errors);
        }

        string[] menu = [.. flag.Variations.Select(v => v.Key)];
        Dictionary<string, string[]> errors = [];
        if (!menu.Contains(offVariation, StringComparer.Ordinal))
        {
            errors[OffVariationField] =
            [
                $"The Off Variation '{offVariation}' isn't in the Flag's menu.",
            ];
        }

        IReadOnlyList<string> notInMenu = parsed.Rollout.CheckMenu(menu);
        if (notInMenu.Count > 0)
        {
            errors[RolloutField] = [.. notInMenu];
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

    private static Dictionary<string, string[]> RolloutErrors(IEnumerable<string> errors) =>
        new() { [RolloutField] = [.. errors] };
}
