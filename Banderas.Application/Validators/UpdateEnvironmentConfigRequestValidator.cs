using System.Text.Json;
using Banderas.Application.DTOs;
using Banderas.Evaluation;
using FluentValidation;

namespace Banderas.Application.Validators;

/// <summary>
/// Validates a config update on its own: every field present, and a rollout the engine accepts. Whether the
/// Off Variation and the rollout's Variations are in the Flag's menu needs the stored Flag, so the service
/// checks that. The rollout is validated, never sanitized.
/// </summary>
public sealed class UpdateEnvironmentConfigRequestValidator
    : AbstractValidator<UpdateEnvironmentConfigRequest>
{
    public UpdateEnvironmentConfigRequestValidator()
    {
        RuleFor(x => x.IsOn).NotNull().WithMessage("'isOn' is required.");

        RuleFor(x => x.OffVariation)
            .NotEmpty()
            .WithMessage("'offVariation' is required: the key of a Variation in the Flag's menu.");

        RuleFor(x => x.Rollout)
            .Custom(
                (rollout, context) =>
                {
                    foreach (string error in RolloutRules.Validate(rollout))
                    {
                        context.AddFailure(error);
                    }
                }
            );
    }
}

/// <summary>
/// Write-time rollout rules: the engine's parsing and validation (ADR-0005), plus no fields the rollout's
/// type doesn't define. The engine ignores unknown fields so an older SDK can read a newer document, but a
/// write that names one is almost always a typo, and every <c>/api/v1</c> request rejects unknown fields.
/// </summary>
internal static class RolloutRules
{
    /// <summary>
    /// The longest rollout document accepted, in characters of its JSON text: the same cap as the strategy
    /// config it replaces (input security model §5). It also bounds the number of roles.
    /// </summary>
    public const int MaxLength = 2000;

    /// <summary>Every reason <paramref name="rollout"/> can't be stored. Empty when it can.</summary>
    public static IEnumerable<string> Validate(JsonElement rollout)
    {
        if (rollout.ValueKind == JsonValueKind.Undefined)
        {
            return ["'rollout' is required: a JSON object with a 'type'."];
        }

        if (rollout.ValueKind != JsonValueKind.Object)
        {
            return ["'rollout' must be a JSON object with a 'type'."];
        }

        string json = rollout.GetRawText();
        if (json.Length > MaxLength)
        {
            return [$"'rollout' must be at most {MaxLength} characters of JSON."];
        }

        RolloutParseResult result = Rollout.Parse(json);
        return result.Rollout is null ? result.Errors : UnknownFields(rollout, result.Rollout);
    }

    private static IEnumerable<string> UnknownFields(JsonElement rollout, Rollout parsed)
    {
        using JsonDocument canonical = JsonDocument.Parse(parsed.ToJson());
        HashSet<string> known =
        [
            .. canonical.RootElement.EnumerateObject().Select(property => property.Name),
        ];
        string type = rollout.GetProperty("type").GetString()!;

        return rollout
            .EnumerateObject()
            .Select(property => property.Name)
            .Where(name => !known.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .Select(name => $"'{name}' isn't a field of a '{type}' rollout.");
    }
}
