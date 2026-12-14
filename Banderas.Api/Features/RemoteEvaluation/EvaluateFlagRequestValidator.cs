using System.Text.Json;
using Banderas.Api.Shared;
using Banderas.Evaluation;
using FluentValidation;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// Validates an evaluation request. Evaluation inputs are <b>rejected, never cleaned</b>: a user ID or
/// role or string Attribute that <see cref="InputSanitizer.Clean"/> would change gives 400. The engine then hashes and matches
/// exactly the bytes the caller sent, as every SDK will (input security model, ADR-0005).
/// </summary>
public sealed class EvaluateFlagRequestValidator : AbstractValidator<EvaluateFlagRequest>
{
    public const int MaxUserIdLength = 256;
    public const int MaxRoles = 50;
    public const int MaxRoleLength = 100;
    public const int MaxAttributes = 50;
    public const int MaxAttributeStringLength = 256;

    /// <summary>The error key for the Attributes; an error about one Attribute adds <c>.</c> and its name.</summary>
    public const string AttributesField = "Attributes";

    private const string NotCleanMessage =
        "must not have leading or trailing whitespace or control characters.";

    public EvaluateFlagRequestValidator()
    {
        RuleFor(x => x.UserId)
            .MaximumLength(MaxUserIdLength)
            .WithMessage($"'userId' must be at most {MaxUserIdLength} characters.")
            .Must(IsClean)
            .WithMessage($"'userId' {NotCleanMessage}")
            .When(x => x.UserId is not null);

        RuleFor(x => x.Roles)
            .Must(roles => roles!.Count <= MaxRoles)
            .WithMessage($"'roles' must have at most {MaxRoles} entries.")
            .When(x => x.Roles is not null);

        RuleForEach(x => x.Roles)
            .NotEmpty()
            .WithMessage("Each role must be a non-empty string.")
            .MaximumLength(MaxRoleLength)
            .WithMessage($"Each role must be at most {MaxRoleLength} characters.")
            .Must(IsClean)
            .WithMessage($"Each role {NotCleanMessage}")
            .When(x => x.Roles is not null);

        RuleFor(x => x.Attributes).Custom(ValidateAttributes).When(x => x.Attributes is not null);
    }

    /// <summary>
    /// At most <see cref="MaxAttributes"/> Attributes; each name valid and not a top-level field; each value a
    /// string, a number that fits <see cref="decimal"/>, or a boolean; each string short and clean. An error
    /// about one Attribute is keyed <c>Attributes.&lt;name&gt;</c>; an invalid name, which can't be a key, is
    /// keyed <c>Attributes</c>.
    /// </summary>
    private static void ValidateAttributes(
        IReadOnlyDictionary<string, JsonElement>? attributes,
        ValidationContext<EvaluateFlagRequest> context
    )
    {
        if (attributes!.Count > MaxAttributes)
        {
            context.AddFailure(
                AttributesField,
                $"'attributes' must have at most {MaxAttributes} entries."
            );
        }

        foreach ((string name, JsonElement value) in attributes)
        {
            if (name is Condition.UserIdAttribute or Condition.RolesAttribute)
            {
                context.AddFailure(
                    $"{AttributesField}.{name}",
                    $"'{name}' isn't an Attribute here: send it as the top-level '{name}' field."
                );
                continue;
            }

            if (!AttributeNameRules.IsValid(name))
            {
                context.AddFailure(
                    AttributesField,
                    $"Attribute name '{Shorten(name)}' must be {AttributeNameRules.Description}."
                );
                continue;
            }

            string? error = CheckValue(value);
            if (error is not null)
            {
                context.AddFailure($"{AttributesField}.{name}", $"'attributes.{name}' {error}");
            }
        }
    }

    /// <summary>
    /// Why an Attribute's value can't be evaluated, or <see langword="null"/> when it can. The value is read by
    /// the engine's own <see cref="AttributeValue.TryFromJson"/>, as <see cref="EvaluationContextMapping"/>
    /// reads it, so the two can't disagree; the switch only words the rejection.
    /// </summary>
    private static string? CheckValue(JsonElement value)
    {
        if (!AttributeValue.TryFromJson(value, out AttributeValue? attribute))
        {
            return value.ValueKind switch
            {
                JsonValueKind.Number =>
                    "must be a number a decimal holds exactly (at most 28 significant digits, "
                        + "magnitude below 7.9e28): numbers compare exactly, never rounded.",
                JsonValueKind.Null => "must be a string, a number or a boolean, not null.",
                _ => "must be a string, a number or a boolean, not an array or an object.",
            };
        }

        return attribute.StringValue switch
        {
            { Length: > MaxAttributeStringLength } =>
                $"must be at most {MaxAttributeStringLength} characters.",
            string text when !IsClean(text) => NotCleanMessage,
            _ => null,
        };
    }

    /// <summary>An invalid name as it can be echoed: at most 100 characters.</summary>
    private static string Shorten(string name) =>
        name.Length <= AttributeNameRules.MaxLength
            ? name
            : string.Concat(name.AsSpan(0, AttributeNameRules.MaxLength), "…");

    private static bool IsClean(string? value) =>
        value is null
        || string.Equals(InputSanitizer.Clean(value), value, StringComparison.Ordinal);
}
