using System.Text.RegularExpressions;
using Banderas.Application.DTOs;
using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Application.Validators;

/// <summary>
/// Validates a create-Flag request. Key, Name, description and tags are checked on the value
/// <see cref="InputSanitizer.Clean"/> produces, which is what the service stores.
/// </summary>
public sealed partial class CreateFlagDefinitionRequestValidator
    : AbstractValidator<CreateFlagDefinitionRequest>
{
    public CreateFlagDefinitionRequestValidator()
    {
        RuleFor(x => x.Key)
            .Must(key => FlagKey.IsValid(InputSanitizer.Clean(key)))
            .WithMessage($"Flag Key must be {FlagKey.Description}.");

        RuleFor(x => x.Name)
            .Must(name => FlagName.IsValid(InputSanitizer.Clean(name)))
            .WithMessage($"Flag Name must be 1–{FlagName.MaxLength} characters and not blank.");

        RuleFor(x => x.Description)
            .Must(description => (InputSanitizer.Clean(description)?.Length ?? 0) <= 500)
            .WithMessage(FlagValidationMessage.DescriptionTooLong.Message);

        RuleFor(x => x.Tags)
            .Must(tags => tags is null || tags.Count <= 20)
            .WithMessage(FlagValidationMessage.TagsTooMany.Message);

        RuleForEach(x => x.Tags)
            .Must(tag => (InputSanitizer.Clean(tag)?.Length ?? 0) <= 50)
            .WithMessage(FlagValidationMessage.TagTooLong.Message)
            .Must(tag =>
                TagPattern().IsMatch((InputSanitizer.Clean(tag) ?? string.Empty).ToLowerInvariant())
            )
            .WithMessage(FlagValidationMessage.TagInvalidCharacters.Message);

        RuleFor(x => (IReadOnlyList<VariationRequest>?)x.Variations)
            .NotNull()
            .WithMessage(VariationValidationMessage.Required.Message)
            .ApplyMenuRules();
    }

    [GeneratedRegex(@"^[a-z0-9\-_]+$")]
    private static partial Regex TagPattern();
}
