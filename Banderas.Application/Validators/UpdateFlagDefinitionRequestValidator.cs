using Banderas.Application.DTOs;
using FluentValidation;

namespace Banderas.Application.Validators;

/// <summary>
/// Validates a flag definition update. The Name is required. Description, tags and Variations may be
/// <see langword="null"/> (no change); when present they follow the create rules.
/// </summary>
public sealed class UpdateFlagDefinitionRequestValidator
    : AbstractValidator<UpdateFlagDefinitionRequest>
{
    public UpdateFlagDefinitionRequestValidator()
    {
        RuleFor(x => x.Name).ValidFlagName();
        RuleFor(x => x.Description).ValidDescription();
        RuleFor(x => x.Tags).ValidTagCount();
        RuleForEach(x => x.Tags).ValidTag();

        // Null is no change. An empty list is rejected: a menu can't be cleared.
        RuleFor(x => x.Variations).ApplyMenuRules();
    }
}
