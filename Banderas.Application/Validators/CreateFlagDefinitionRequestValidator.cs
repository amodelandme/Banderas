using Banderas.Application.DTOs;
using Banderas.Domain.ValueObjects;
using FluentValidation;

namespace Banderas.Application.Validators;

/// <summary>
/// Validates a create-Flag request. Key, Name, description and tags are checked on the value
/// <see cref="InputSanitizer.Clean"/> produces, which is what the service stores.
/// </summary>
public sealed class CreateFlagDefinitionRequestValidator
    : AbstractValidator<CreateFlagDefinitionRequest>
{
    public CreateFlagDefinitionRequestValidator()
    {
        RuleFor(x => x.Key)
            .Must(key => FlagKey.IsValid(InputSanitizer.Clean(key)))
            .WithMessage($"Flag Key must be {FlagKey.Description}.");

        RuleFor(x => x.Name).ValidFlagName();
        RuleFor(x => x.Description).ValidDescription();
        RuleFor(x => x.Tags).ValidTagCount();
        RuleForEach(x => x.Tags).ValidTag();

        RuleFor(x => (IReadOnlyList<VariationRequest>?)x.Variations)
            .NotNull()
            .WithMessage(VariationValidationMessage.Required.Message)
            .ApplyMenuRules();
    }
}
